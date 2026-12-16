using System.Text;
using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// #899 Win-16 (the Windows copy of the mac's U4d-2,
/// <c>UndoAddSectionStepTests.swift</c>): Add Section keeps every decision it
/// makes today and writes nothing until ONE step is made (action
/// <c>addSection</c>, made by the sheet, holds the course, its section the
/// new number): the new section's folder one <c>createTree</c>, each
/// course-level page given keys a change planned from the bytes read, and
/// <c>section_numbers</c> and <c>num_sections</c> as <c>editJSON</c>. A
/// refused step writes nothing and puts the in-memory settings back; the
/// <c>sectionAdded</c> trail line is written after the step only.
///
/// <para>Every test runs on its own list, LIVE, in folders under the temporary folder only.</para>
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class UndoAddSectionStepTests : IDisposable
{
    // ---- Stored properties -----------------------------------------------------------

    private const string Created = "2026-09-08T07:00:00.000-0400";
    private const string LoopsBefore = "---\ntitle: Loops\ncreatedSection1: 2026-09-08T07:00:00.000-0400\npublishForSection1: false\n---\nBody.\n";
    private const string ConfigBefore = "{\"course_code\":\"ICS3U\",\"course_name\":\"Introduction to Computer Science\",\"section_numbers\":[1],\"num_sections\":1,\"per_section_folders\":[\"All Classes\"],\"per_section_files\":[]}";

    private readonly string _root = Directory.CreateTempSubdirectory("plantoir-undo-add-section").FullName;
    private readonly List<UndoTrailLine> _trail = [];

    // ---- Computed properties ---------------------------------------------------------

    private string ListFolder => Path.Combine(_root, "list");
    private string CourseFolder => Path.Combine(_root, "courses", "ICS3U");
    private string SectionTwo => Path.Combine(CourseFolder, "section2");
    private string Loops => Path.Combine(CourseFolder, "Concepts", "Loops.md");
    private string ConfigFile => Path.Combine(CourseFolder, "course_config.json");
    private string TrailPath => Path.Combine(_root, "activity.txt");

    // ---- Initializer -----------------------------------------------------------------

    public UndoAddSectionStepTests()
    {
        ActivityTrail.SetCustomLogPathForTesting(TrailPath);
    }

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        SectionAdder.AfterThePlanIsRead = null;
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private UndoForThisProcess List() => new(ListFolder, UndoMode.Live, _trail.Add);

    /// <summary>The mac's recording: section 1 (its landing page and one class page) and one course-level page carrying section 1's keys.</summary>
    private Course MakeCourse(string classPage = "---\ntitle: Unit 1, Day 1\npublish: true\n---\n## Agenda\n")
    {
        Course course = SectionAdderTests.MakeCourse(_root, "ICS3U", ConfigBefore);
        WriteText(Path.Combine(CourseFolder, "section1", "index.md"),
            "---\ntitle: Grade 11 Introduction to Computer Science, Section 1\ncreated: 2026-08-10T14:30:00.000-0400\npublish: true\n---\n# Most Recent Class\n");
        WriteText(Path.Combine(CourseFolder, "section1", "All Classes", "Unit 1, Day 1.md"), classPage);
        WriteText(Loops, LoopsBefore);
        return course;
    }

    private static void WriteText(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new UTF8Encoding(false).GetBytes(text));
    }

    private static void Add(Course course, UndoForThisProcess list) =>
        SectionAdder.AddSection(2, course, Created, list, list.Door());

    /// <summary>Every op of the newest step as "kind path".</summary>
    private List<string> NewestStepOps()
    {
        var ops = new List<string>();
        JsonObject begin = WindowsActionsOnTheMacFixture.NewestBegin(ListFolder)!;
        foreach (JsonNode? op in begin["step"]!["ops"]!.AsArray())
            ops.Add((string)op!["kind"]! + " " + (string)op["path"]!);
        return ops;
    }

    private int SectionAddedLines()
    {
        if (!File.Exists(TrailPath)) return 0;
        int count = 0;
        foreach (string line in File.ReadAllLines(TrailPath))
        {
            if (line.Contains("added section 2;", StringComparison.Ordinal)) count++;
        }
        return count;
    }

    private static List<int> Numbers(Course course)
    {
        var numbers = new List<int>();
        foreach (int number in course.Configuration.SectionNumbers) numbers.Add(number);
        return numbers;
    }

    /// <summary>
    /// 1. Add Section is ONE step, <c>addSection</c> made by the sheet: the
    /// course-level page, the two settings members and the new section's
    /// folder made whole. MUST FAIL before Win-16 (no step).
    /// </summary>
    [Fact]
    public void AddSectionIsOneStep()
    {
        Course course = MakeCourse();
        UndoForThisProcess list = List();

        Add(course, list);

        Assert.Equal(new[] { "addSection" }, WindowsActionsOnTheMacFixture.BeginKeys(ListFolder));
        JsonObject begin = WindowsActionsOnTheMacFixture.NewestBegin(ListFolder)!;
        Assert.StartsWith("sheet", (string)begin["step"]!["madeBy"]!, StringComparison.Ordinal);
        List<string> ops = NewestStepOps();
        Assert.Contains("createTree courses/ICS3U/section2", ops);
        Assert.Contains("editJSON courses/ICS3U/course_config.json", ops);
        bool loopsInTheStep = ops.Contains("editLine courses/ICS3U/Concepts/Loops.md") || ops.Contains("writeFile courses/ICS3U/Concepts/Loops.md");
        Assert.True(loopsInTheStep, "the course-level page is not in the step: " + string.Join(", ", ops));
        Assert.Equal(new[] { 1, 2 }, Numbers(course));
        Assert.Contains("\"section_numbers\"", File.ReadAllText(ConfigFile), StringComparison.Ordinal);
        Assert.Contains("createdSection2: " + Created, File.ReadAllText(Loops), StringComparison.Ordinal);
        Assert.Equal(1, SectionAddedLines());
    }

    /// <summary>
    /// 2. Nothing is on disk until the step: once every page and setting is
    /// read, no section folder, the settings and the course-level page as
    /// they were. Then the new section is today's tree. MUST FAIL before
    /// Win-16 (the folder is made first).
    /// </summary>
    [Fact]
    public void NothingIsOnDiskBeforeTheStep()
    {
        Course course = MakeCourse();
        UndoForThisProcess list = List();
        var seen = new List<string>();
        SectionAdder.AfterThePlanIsRead = () =>
        {
            if (Directory.Exists(SectionTwo)) seen.Add("the section folder");
            if (File.ReadAllText(ConfigFile) != ConfigBefore) seen.Add("the settings");
            if (File.ReadAllText(Loops) != LoopsBefore) seen.Add("the course-level page");
            if (SectionAddedLines() > 0) seen.Add("the trail line");
        };

        Add(course, list);

        Assert.Empty(seen);
        Assert.Equal("---\ntitle: Grade 11 Introduction to Computer Science, Section 2\ncreated: " + Created + "\npublish: true\n---\n# Most Recent Class\n",
            File.ReadAllText(Path.Combine(SectionTwo, "index.md")));
        Assert.Equal("---\ntitle: Unit 1, Day 1\npublish: true\n---\n## Agenda\n",
            File.ReadAllText(Path.Combine(SectionTwo, "All Classes", "Unit 1, Day 1.md")));
        Assert.True(File.Exists(Path.Combine(SectionTwo, "All Classes", "index.md")), "the per-section folder's index.md from the template");
    }

    /// <summary>
    /// 3. A step refused (something put at the section's place after the
    /// plan) writes nothing: no page given keys, no settings, the in-memory
    /// settings put back, no trail line, and the add says so. MUST FAIL
    /// before Win-16 (the settings are written).
    /// </summary>
    [Fact]
    public void ARefusedStepWritesNothingAndPutsTheSettingsBack()
    {
        Course course = MakeCourse();
        UndoForThisProcess list = List();
        SectionAdder.AfterThePlanIsRead = () =>
        {
            Directory.CreateDirectory(SectionTwo);
            File.WriteAllText(Path.Combine(SectionTwo, "theirs.md"), "THEIRS\n");
        };

        Assert.Throws<SectionAdder.SectionAddException>(() => Add(course, list));

        Assert.Equal(ConfigBefore, File.ReadAllText(ConfigFile));
        Assert.Equal(LoopsBefore, File.ReadAllText(Loops));
        Assert.Equal(new[] { 1 }, Numbers(course));
        Assert.Equal(new[] { "theirs.md" }, Directory.GetFileSystemEntries(SectionTwo).Select(Path.GetFileName).ToArray());
        Assert.Equal(0, SectionAddedLines());
        Assert.Empty(WindowsActionsOnTheMacFixture.AppliedBegins(ListFolder));
    }

    /// <summary>
    /// 3b. A course-level page another program changes after it was read (it
    /// gives the page section 2's keys itself, as another window adding the
    /// same section would) is never written over: the step is refused, the
    /// page keeps the other program's text, and nothing lands.
    /// </summary>
    [Fact]
    public void ACourseLevelPageChangedAfterThePlanIsNotWrittenOver()
    {
        Course course = MakeCourse();
        UndoForThisProcess list = List();
        const string theirs = "---\ntitle: Loops\ncreatedSection1: 2026-09-08T07:00:00.000-0400\npublishForSection1: false\ncreatedSection2: 2026-01-01T07:00:00.000-0400\n---\nTheir body.\n";
        SectionAdder.AfterThePlanIsRead = () => WriteText(Loops, theirs);

        Assert.Throws<SectionAdder.SectionAddException>(() => Add(course, list));

        Assert.Equal(theirs, File.ReadAllText(Loops));
        Assert.False(Directory.Exists(SectionTwo), "the section folder was made");
        Assert.Equal(new[] { 1 }, Numbers(course));
    }

    /// <summary>
    /// 3c. A step that stops part way (the settings changed by another
    /// program at their swap, and the page before them cannot be put back)
    /// reaches the sheet through its slot for a failed add, in the door's own
    /// sentence, which names where the page's earlier content is kept; the
    /// in-memory numbers are put back. MUST FAIL before the Win-16 review's
    /// LOW 1 fix (the part-way error escaped the sheet).
    /// </summary>
    [Fact]
    public void AStepLeftPartWayReachesTheSheet()
    {
        Course course = MakeCourse();
        UndoForThisProcess list = List();
        var seams = new UndoSeams
        {
            BeforeEachSwap = (index, path) =>
            {
                if (string.Equals(path, ConfigFile, StringComparison.OrdinalIgnoreCase))
                    File.WriteAllText(ConfigFile, ConfigBefore + " ");
            },
            PutBackFailsAt = index => true,
        };
        var door = new UndoDoor(list.Journal, list.Mode, list.Maintainers, seams: seams, trail: list.Trail);

        var failed = Assert.Throws<SectionAdder.SectionAddException>(() => SectionAdder.AddSection(2, course, Created, list, door));

        Assert.False(string.IsNullOrWhiteSpace(failed.Message));
        Assert.Equal(new[] { 1 }, Numbers(course));
        Assert.Equal(0, SectionAddedLines());
    }

    /// <summary>
    /// 4. Kept from today's walk (the mac's <c>extendNewSectionPages</c>): a
    /// page in the new section that carries per-section keys gets the new
    /// pair too, counted on the trail with the course-level page.
    /// </summary>
    [Fact]
    public void ANewSectionPageWithSectionKeysGetsThePairToo()
    {
        Course course = MakeCourse("---\ntitle: Unit 1, Day 1\ncreatedSection1: 2026-08-10T14:30:00.000-0400\npublishForSection1: true\n---\n## Agenda\n");
        UndoForThisProcess list = List();

        Add(course, list);

        string copy = File.ReadAllText(Path.Combine(SectionTwo, "All Classes", "Unit 1, Day 1.md"));
        Assert.Contains("createdSection2: " + Created + "\npublishForSection2: true\n", copy, StringComparison.Ordinal);
        Assert.Contains("added section 2; 2 pages shared by every section", File.ReadAllText(TrailPath), StringComparison.Ordinal);
    }

    /// <summary>5. A section already listed, or a folder at its place: today's error, before anything is planned; no step.</summary>
    [Fact]
    public void TodaysErrorsComeBeforeAnyStep()
    {
        Course course = MakeCourse();
        UndoForThisProcess list = List();

        Assert.Throws<SectionAdder.SectionAddException>(() => SectionAdder.AddSection(1, course, Created, list, list.Door()));
        Directory.CreateDirectory(SectionTwo);
        var inTheWay = Assert.Throws<SectionAdder.SectionAddException>(() => Add(course, list));

        Assert.Contains("is already on disk", inTheWay.Message, StringComparison.Ordinal);
        Assert.Empty(WindowsActionsOnTheMacFixture.BeginKeys(ListFolder));
        Assert.Equal(ConfigBefore, File.ReadAllText(ConfigFile));
    }

    /// <summary>
    /// 6. Undo takes the section's folder away and puts the page and the
    /// settings back; Redo makes them again. MUST FAIL before Win-16
    /// (nothing to undo).
    /// </summary>
    [Fact]
    public void UndoRemovesTheSectionAndRedoPutsItBack()
    {
        Course course = MakeCourse();
        UndoForThisProcess list = List();
        Add(course, list);
        byte[] indexBytes = File.ReadAllBytes(Path.Combine(SectionTwo, "index.md"));

        UndoOutcome undone = list.Door().Undo();

        Assert.True(undone.Kind == UndoOutcomeKind.Undone, "undo: " + undone.Kind);
        Assert.False(Directory.Exists(SectionTwo), "the section folder is still there");
        Assert.Equal(LoopsBefore, File.ReadAllText(Loops));
        CourseConfiguration reread = CourseConfiguration.Load(ConfigFile);
        Assert.Equal(new[] { 1 }, reread.SectionNumbers.ToArray());

        UndoOutcome redone = list.Door().Redo();

        Assert.True(redone.Kind == UndoOutcomeKind.Redone, "redo: " + redone.Kind);
        Assert.Equal(indexBytes, File.ReadAllBytes(Path.Combine(SectionTwo, "index.md")));
        Assert.Equal(new[] { 1, 2 }, CourseConfiguration.Load(ConfigFile).SectionNumbers.ToArray());
    }
}
