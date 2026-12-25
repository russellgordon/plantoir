using System.Text;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #1187: a page saved by an old editor, not in UTF-8, is never written back
/// without the letters that cannot be read. An action that would change such
/// a page leaves every byte of it alone, as the mac does
/// (<c>JournaledStep.readText</c> gives nil): Make Room names the class, an
/// action of all or none is refused, a page only followed for its links is
/// passed over.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class PagesThatAreNotUtf8Tests : IDisposable
{
    // ---- Stored properties -----------------------------------------------------------

    /// <summary>"Café" as an old editor saves it (Windows-1252), which is not UTF-8.</summary>
    private static readonly byte[] CafeInAnOldEncoding = [(byte)'C', (byte)'a', (byte)'f', 0xE9, (byte)'\n'];

    private readonly string _folder = Directory.CreateTempSubdirectory("plantoir-not-utf8").FullName;

    // ---- Computed properties ---------------------------------------------------------

    private string CourseFolder => Path.Combine(_folder, "courses", "ICS3U");
    private string FrontPage => Path.Combine(CourseFolder, "section1", "index.md");
    private string Loops => Path.Combine(CourseFolder, "Concepts", "Loops.md");

    // ---- Initializer -----------------------------------------------------------------

    public PagesThatAreNotUtf8Tests()
    {
        ActivityTrail.SetCustomLogPathForTesting(Path.Combine(_folder, "trail.txt"));
        File.WriteAllText(Path.Combine(_folder, "preview.ps1"), "# marker");
        File.WriteAllText(Path.Combine(_folder, "deploy.ps1"), "# marker");
        Directory.CreateDirectory(Path.Combine(CourseFolder, "section1", "All Classes"));
        Directory.CreateDirectory(Path.Combine(CourseFolder, "Concepts"));
        File.WriteAllText(Path.Combine(CourseFolder, "course_config.json"), """
            { "course_code": "ICS3U", "course_name": "Computer Science", "deploy_target": "netlify",
              "num_sections": 1, "per_section_folders": ["All Classes"], "per_section_files": [],
              "shared_folders": ["Concepts"], "section_numbers": [1] }
            """);
        TimetableMemory.Write(_folder, "ICS3U", 1,
            Enumerable.Range(0, 12).Select(index => new DateOnly(2026, 9, 8).AddDays(index * 2)), "block H", new DateOnly(2026, 8, 14));
        Class("Unit 1, Day 1", "2026-09-08");
        Class("Unit 1, Day 2", "2026-09-10");
        Class("Unit 2, Day 1", "2026-09-12");
        File.WriteAllText(FrontPage, "---\ntitle: Home\ncreated: 2026-09-08T07:00:00.000-0400\n---\n# Most Recent Class\n\n![[Unit 1, Day 1]]\n");
        File.WriteAllText(Loops, "---\ntitle: Loops\npublishForSection1: true\ncreatedSection1: 2026-09-08T07:00:00.000-0400\n---\nFirst met in [[Unit 1, Day 2]].\n");
    }

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        try { Directory.Delete(_folder, recursive: true); } catch { }
    }

    private AssistWorkspace Open() => new(_folder, new FakeLauncher());

    private Course TheCourse() => Open().Course("ICS3U");

    private string ClassPath(string title) => Path.Combine(CourseFolder, "section1", "All Classes", title + ".md");

    private void Class(string title, string date) =>
        File.WriteAllText(ClassPath(title), $"---\ntitle: {title}\npublish: true\ncreated: {date}T07:00:00.000-0400\n---\nBody.\n");

    /// <summary>The page with "Café" at its end in the old encoding; its bytes, to be found unchanged.</summary>
    private static byte[] InAnOldEncoding(string path)
    {
        byte[] bytes = [.. File.ReadAllBytes(path), .. CafeInAnOldEncoding];
        File.WriteAllBytes(path, bytes);
        return bytes;
    }

    private AssistResult MakeRoomAtDayTwo()
    {
        var workspace = Open();
        return workspace.ApplyInsertClasses(workspace.PlanInsertClasses("ICS3U", 1, unit: 1, atDay: 2, count: 1));
    }

    [Fact]
    public void MakingRoomNamesAClassItWouldRenameAndLeavesItsPageAlone()
    {
        byte[] before = InAnOldEncoding(ClassPath("Unit 1, Day 2"));

        AssistResult result = MakeRoomAtDayTwo();

        Assert.Equal(before, File.ReadAllBytes(ClassPath("Unit 1, Day 2")));
        Assert.False(File.Exists(ClassPath("Unit 1, Day 3")), "the page was written under its new name");
        Assert.Contains(AssistWording.PagesAChangeCouldNotFinish(new[] { "Unit 1, Day 2" }), result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void MakingRoomNamesAClassItWouldGiveAnotherDayAndDoesTheRest()
    {
        byte[] before = InAnOldEncoding(ClassPath("Unit 2, Day 1"));

        AssistResult result = MakeRoomAtDayTwo();

        Assert.Equal(before, File.ReadAllBytes(ClassPath("Unit 2, Day 1")));
        Assert.True(File.Exists(ClassPath("Unit 1, Day 3")), "the class after the new one was not renamed");
        Assert.Contains(AssistWording.PagesAChangeCouldNotFinish(new[] { "Unit 2, Day 1" }), result.Message, StringComparison.Ordinal);
    }

    /// <summary>The page's link is neither changed nor counted, in the plan or in the answer.</summary>
    [Fact]
    public void MakingRoomPassesOverAPageOnlyFollowedForItsLinks()
    {
        byte[] before = InAnOldEncoding(Loops);
        var workspace = Open();
        InsertPlan plan = workspace.PlanInsertClasses("ICS3U", 1, unit: 1, atDay: 2, count: 1);

        AssistResult result = workspace.ApplyInsertClasses(plan);

        Assert.Equal(before, File.ReadAllBytes(Loops));
        Assert.Contains("updated 0 links", result.Message, StringComparison.Ordinal);
        Assert.Equal(0, plan.LinksToRewrite);
        Assert.True(File.Exists(ClassPath("Unit 1, Day 3")), "the class after the new one was not renamed");
    }

    /// <summary>UTF-8 with a byte-order mark is UTF-8: the page is changed as any other is.</summary>
    [Fact]
    public void APageWithAByteOrderMarkIsStillChanged()
    {
        string page = ClassPath("Unit 2, Day 1");
        File.WriteAllText(page, File.ReadAllText(page) + "Café\n", new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

        AssistResult result = MakeRoomAtDayTwo();

        string after = File.ReadAllText(page);
        Assert.Contains("Café\n", after, StringComparison.Ordinal);
        Assert.DoesNotContain("2026-09-12", after, StringComparison.Ordinal);
        Assert.DoesNotContain(AssistWording.PagesAChangeCouldNotFinish(new[] { "Unit 2, Day 1" }), result.Message, StringComparison.Ordinal);
    }

    /// <summary>A hide is all or none: refused with the page named, and the other page asked for is not hidden either.</summary>
    [Fact]
    public async Task HidingPagesIsRefusedAndTheOldPageNamed()
    {
        byte[] before = InAnOldEncoding(ClassPath("Unit 1, Day 2"));
        string other = File.ReadAllText(ClassPath("Unit 1, Day 1"));
        var workspace = Open();
        PublishPlan plan = workspace.PlanPublish("ICS3U", 1, new[] { "Unit 1, Day 1", "Unit 1, Day 2" }, draft: true, publishes: false);

        AssistRefusal refusal = await Assert.ThrowsAsync<AssistRefusal>(() => workspace.Apply(plan, preview: false));

        Assert.Equal(before, File.ReadAllBytes(ClassPath("Unit 1, Day 2")));
        Assert.Equal(other, File.ReadAllText(ClassPath("Unit 1, Day 1")));
        Assert.Contains(SaveThatStopped.CouldNotBeSaved + ": Unit 1, Day 2", refusal.Message, StringComparison.Ordinal);
    }

    /// <summary>A page a plan only looks at stops nothing: the whole unit is hidden, though a page elsewhere is not UTF-8.</summary>
    [Fact]
    public async Task HidingAUnitGoesOnPastAnOldPageItDoesNotChange()
    {
        byte[] before = InAnOldEncoding(ClassPath("Unit 2, Day 1"));

        await Open().ApplyWholeUnit("ICS3U", 1, 1, publishing: false, preview: false);

        Assert.Equal(before, File.ReadAllBytes(ClassPath("Unit 2, Day 1")));
        Assert.Contains("publish: false", File.ReadAllText(ClassPath("Unit 1, Day 1")), StringComparison.Ordinal);
        Assert.Contains("publish: false", File.ReadAllText(ClassPath("Unit 1, Day 2")), StringComparison.Ordinal);
    }

    /// <summary>The front page kept true by its rule after a hide is left as it is; the hide itself is done.</summary>
    [Fact]
    public async Task AnOldFrontPageIsNotPointedAtAnotherClass()
    {
        byte[] before = InAnOldEncoding(FrontPage);
        var workspace = Open();

        await workspace.Apply(workspace.PlanPublish("ICS3U", 1, new[] { "Unit 1, Day 1" }, draft: true, publishes: false), preview: false);

        Assert.Equal(before, File.ReadAllBytes(FrontPage));
        Assert.Contains("publish: false", File.ReadAllText(ClassPath("Unit 1, Day 1")), StringComparison.Ordinal);
    }

    /// <summary>Changing the word for a unit refuses before anything moves, in the sentence for a page that cannot be read.</summary>
    [Fact]
    public void ChangingTheWordForAUnitIsRefusedForAnOldClassPage()
    {
        byte[] before = InAnOldEncoding(ClassPath("Unit 1, Day 2"));

        var problem = Assert.Throws<UnitWordRenameProblem>(() => ChangeTheWord());

        Assert.Equal(UnitWordRenameWording.ProblemPageUnreadable("ICS3U", 1, "Unit 1, Day 2"), problem.Message);
        Assert.Equal(before, File.ReadAllBytes(ClassPath("Unit 1, Day 2")));
        Assert.True(File.Exists(ClassPath("Unit 1, Day 1")), "a class was renamed all the same");
    }

    [Fact]
    public void ChangingTheWordForAUnitPassesOverAnOldPageThatLinksToAClass()
    {
        byte[] before = InAnOldEncoding(Loops);

        UnitWordRenameOutcome outcome = ChangeTheWord();

        Assert.Equal(before, File.ReadAllBytes(Loops));
        // The front page's link to Unit 1, Day 1; never the old page's.
        Assert.Equal(1, outcome.LinksRewritten);
        Assert.True(File.Exists(ClassPath("Module 1, Day 2")), "the classes were not renamed");
    }

    private UnitWordRenameOutcome ChangeTheWord()
    {
        Course course = TheCourse();
        var list = new UndoForThisProcess(Path.Combine(_folder, "list"), null);
        UnitWordRenamePlan plan = UnitWordRenamer.Plan("Unit", "Module", UnitWordRenamer.Facts(course));
        return UnitWordRenamer.Rename(plan, course, Path.Combine(_folder, "courses"), list, list.Door());
    }

    [Fact]
    public void AddingASectionGivesAnOldSharedPageNoKeys()
    {
        InAnOldEncoding(Loops);

        SectionAdder.CourseLevelPlan plan = SectionAdder.PlanCourseLevelPages(TheCourse(), 2, "2026-09-09T07:00:00.000-0400");

        Assert.DoesNotContain(plan.Pages, page => page.FullPath == Loops);
        Assert.Equal(0, plan.GivenKeys);
    }

    /// <summary>Restore Section, from the menu and from the assistant: a shared page the backup had with other settings, and one made since.</summary>
    [Fact]
    public void RestoringASectionLeavesAnOldSharedPageAlone()
    {
        string payload = Path.Combine(_folder, "payload");
        Directory.CreateDirectory(Path.Combine(payload, "Concepts"));
        File.WriteAllText(Path.Combine(payload, "Concepts", "Loops.md"), File.ReadAllText(Loops).Replace("publishForSection1: true", "publishForSection1: false"));
        InAnOldEncoding(Loops);
        string madeSince = Path.Combine(CourseFolder, "Concepts", "Arrays.md");
        File.WriteAllText(madeSince, "---\ntitle: Arrays\npublishForSection1: true\n---\nBody.\n");
        InAnOldEncoding(madeSince);

        Assert.Empty(CourseRestorer.PlanPerSectionKeysFromTheMenu(1, "ICS3U", CourseFolder, payload).Pages);
        Assert.Empty(CourseRestorer.PlanPerSectionKeysForTheAssistant(1, CourseFolder, payload).Pages);
    }
}

/// <summary>#1187, Show on Front Page: the teacher's own choice of class, on the mac's recorded morning.</summary>
[Collection(SharedActivityState.Name)]
public sealed class AnOldFrontPageIsNotRewrittenTests : IDisposable
{
    // ---- Stored properties -----------------------------------------------------------

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-old-front-page-");

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    [Fact]
    public void ShowOnFrontPageSaysItCouldNotSaveAndLeavesThePageAlone()
    {
        string folder = Path.Combine(_root, "wf");
        WindowsActionsOnTheMacFixture.Lay(folder, WindowsActionsOnTheMacFixture.Recorded("showTodaysClassOnTheFrontPage"));
        string frontPage = UndoDoor.FullPath(folder, "courses/ICS3U/section1/index.md");
        byte[] before = [.. File.ReadAllBytes(frontPage), (byte)'C', (byte)'a', (byte)'f', 0xE9, (byte)'\n'];
        File.WriteAllBytes(frontPage, before);
        var workspace = new AssistWorkspace(folder, new FakeLauncher())
        {
            Surface = AssistSurface.Menu,
            UndoList = new UndoForThisProcess(Path.Combine(_root, "state", "undo"), null),
        };
        var morning = new DateOnly(2026, 9, 30);
        TodaysClassOnTheFrontPage.Offering offer = workspace.TodaysClassOffer("ICS3U", 1, morning)
            ?? throw new InvalidOperationException("the morning offers nothing");

        var outcome = workspace.ShowTodaysClass("ICS3U", 1, morning, offer);

        Assert.IsType<TodaysClassOnTheFrontPage.Outcome.CouldNotSave>(outcome);
        Assert.Equal(before, File.ReadAllBytes(frontPage));
    }
}
