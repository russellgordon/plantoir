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
/// (<c>JournaledStep.textAsPlanned</c> gives nil): a plan leaves the page out
/// and does the rest, Make Room names the class, and a page only followed for
/// its links is passed over.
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

    /// <summary>#1197: the assistant's Duplicate of a page that cannot be read is refused, and nothing is made or moved.</summary>
    [Fact]
    public void TheAssistantDoesNotDuplicateAPageItCannotRead()
    {
        byte[] before = InAnOldEncoding(ClassPath("Unit 1, Day 1"));

        var refused = Assert.Throws<AssistRefusal>(() => Open().PlanDuplicateClass("ICS3U", 1, "Unit 1, Day 1"));

        Assert.Equal(ClassChangeWording.CouldNotBeRead("Unit 1, Day 1"), refused.Message);
        Assert.Equal(before, File.ReadAllBytes(ClassPath("Unit 1, Day 1")));
        Assert.False(File.Exists(ClassPath("Unit 1, Day 3")), "the classes after the page were moved");
    }

    /// <summary>#1197: Add Class… as a copy of a page that cannot be read is refused with the mac's sentence, and no page is made.</summary>
    [Fact]
    public void TheMenuDoesNotDuplicateAPageItCannotRead()
    {
        byte[] before = InAnOldEncoding(ClassPath("Unit 1, Day 1"));

        var refused = Assert.Throws<AssistRefusal>(
            () => Open().PlanMenuDuplicate("ICS3U", 1, "section1/All Classes/Unit 1, Day 1.md"));

        Assert.Equal(AssistWording.NoPageCalledFromTheMenu("Unit 1, Day 1", "ICS3U", "1"), refused.Message);
        Assert.Equal(before, File.ReadAllBytes(ClassPath("Unit 1, Day 1")));
        Assert.False(File.Exists(ClassPath("Unit 2, Day 2")), "a copy was made");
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

    /// <summary>A hide leaves the old page out, as a name that finds no page, and hides the other one asked for.</summary>
    [Fact]
    public async Task HidingPagesLeavesAnOldPageOutAndHidesTheRest()
    {
        byte[] before = InAnOldEncoding(ClassPath("Unit 1, Day 2"));
        var workspace = Open();
        PublishPlan plan = workspace.PlanPublish("ICS3U", 1, new[] { "Unit 1, Day 1", "Unit 1, Day 2" }, draft: true, publishes: false);

        await workspace.Apply(plan, preview: false);

        Assert.Equal(before, File.ReadAllBytes(ClassPath("Unit 1, Day 2")));
        Assert.Equal(new[] { "Unit 1, Day 2" }, plan.UnknownNames);
        Assert.Contains("publish: false", File.ReadAllText(ClassPath("Unit 1, Day 1")), StringComparison.Ordinal);
    }

    /// <summary>A place names its own page only: never another page that has the same name.</summary>
    [Fact]
    public void AnOldPageNamedByItsPlaceIsNotAnotherPageOfTheSameName()
    {
        InAnOldEncoding(Loops);
        File.WriteAllText(Path.Combine(CourseFolder, "section1", "Loops.md"), "---\ntitle: Loops\npublish: true\n---\nBody.\n");

        PublishPlan plan = Open().PlanPublish("ICS3U", 1, new[] { "Concepts/Loops", "Unit 1, Day 1" }, draft: true, publishes: false);

        Assert.Equal(new[] { "Concepts/Loops" }, plan.UnknownNames);
        Assert.DoesNotContain(plan.Changing, page => page.Title == "Loops");
    }

    /// <summary>A class that is published goes up, though a hidden page it links to is not UTF-8.</summary>
    [Fact]
    public async Task PublishingAClassLeavesOutAnOldPageItLinksTo()
    {
        byte[] before = AHiddenOldPageThatAHiddenClassLinksTo();
        var workspace = Open();
        PublishPlan plan = workspace.PlanPublish("ICS3U", 1, new[] { "Unit 2, Day 1" });

        await workspace.Apply(plan, preview: false);

        Assert.DoesNotContain(plan.Changing, page => page.Title == "Loops");
        Assert.Equal(before, File.ReadAllBytes(Loops));
        Assert.Contains("publish: true", File.ReadAllText(ClassPath("Unit 2, Day 1")), StringComparison.Ordinal);
    }

    /// <summary>Unit 2, Day 1 hidden, linking to Loops, which is hidden and in the old encoding; Loops' bytes.</summary>
    private byte[] AHiddenOldPageThatAHiddenClassLinksTo()
    {
        File.WriteAllText(ClassPath("Unit 2, Day 1"), "---\ntitle: Unit 2, Day 1\npublish: false\ncreated: 2026-09-12T07:00:00.000-0400\n---\nSee [[Loops]].\n");
        File.WriteAllText(Loops, "---\ntitle: Loops\npublishForSection1: false\ncreatedSection1: 2025-09-08T07:00:00.000-0400\n---\nBody.\n");
        return InAnOldEncoding(Loops);
    }

    /// <summary>The pages the menu's sheet lists to tick: never one that ticking would not change.</summary>
    [Fact]
    public void AnOldPageIsNotListedToTick()
    {
        InAnOldEncoding(ClassPath("Unit 1, Day 2"));

        AssistWorkspace.MenuPages listed = Open().PagesToTick("ICS3U", 1, publishing: false);

        Assert.DoesNotContain(listed.Offered, page => page.Title == "Unit 1, Day 2");
        Assert.Contains(listed.Offered, page => page.Title == "Unit 1, Day 1");
    }

    private static Timetable TheNextYearsDates() =>
        Timetable.FromDates(Enumerable.Range(0, 12).Select(index => new DateOnly(2027, 9, 7).AddDays(index * 2)).ToList(), "block H");

    /// <summary>The old class still holds its place in the count, so the class after it gets its own day and not the old one's.</summary>
    [Fact]
    public void ReDatingLeavesAnOldClassAndAnOldPageOutAndDatesTheRest()
    {
        byte[] loops = AHiddenOldPageThatAHiddenClassLinksTo();
        byte[] dayTwo = InAnOldEncoding(ClassPath("Unit 1, Day 2"));
        var workspace = Open();
        ReDatePlan plan = workspace.PlanReDate("ICS3U", 1, TheNextYearsDates(), Array.Empty<string>(), Array.Empty<int>());

        workspace.ApplyReDate(plan);

        Assert.Equal(dayTwo, File.ReadAllBytes(ClassPath("Unit 1, Day 2")));
        Assert.Equal(loops, File.ReadAllBytes(Loops));
        Assert.Contains("created: 2027-09-07", File.ReadAllText(ClassPath("Unit 1, Day 1")), StringComparison.Ordinal);
        Assert.Contains("created: 2027-09-11", File.ReadAllText(ClassPath("Unit 2, Day 1")), StringComparison.Ordinal);
        Assert.Equal(3, plan.ClassCount);
        Assert.DoesNotContain(plan.Problems, problem => problem.Contains("Unit 1, Day 2", StringComparison.Ordinal));
    }

    /// <summary>The year begins on the first date, though the class on that day is left out.</summary>
    [Fact]
    public void ReDatingPastAnOldFirstClassStillBeginsOnTheFirstDay()
    {
        InAnOldEncoding(ClassPath("Unit 1, Day 1"));
        string keyLinks = Path.Combine(CourseFolder, "section1", "Key Links.md");
        File.WriteAllText(keyLinks, "---\ntitle: Key Links\npublish: true\ncreated: 2026-09-08T07:00:00.000-0400\n---\nBody.\n");
        var workspace = Open();
        ReDatePlan plan = workspace.PlanReDate("ICS3U", 1, TheNextYearsDates(), Array.Empty<string>(), Array.Empty<int>());

        workspace.ApplyReDate(plan);

        Assert.Equal(new DateOnly(2027, 9, 7), plan.FirstDay);
        Assert.Contains("created: 2027-09-07", File.ReadAllText(keyLinks), StringComparison.Ordinal);
    }

    /// <summary>An old class that a re-date of other classes does not name still begins the year on its own day.</summary>
    [Fact]
    public void ReDatingOnlyTheSecondClassKeepsTheYearsFirstDayFromAnOldFirstClass()
    {
        Class("Unit 1, Day 1", "2027-09-07");
        InAnOldEncoding(ClassPath("Unit 1, Day 1"));
        string keyLinks = Path.Combine(CourseFolder, "section1", "Key Links.md");
        File.WriteAllText(keyLinks, "---\ntitle: Key Links\npublish: true\ncreated: 2026-09-08T07:00:00.000-0400\n---\nBody.\n");
        var workspace = Open();

        workspace.ApplyReDate(workspace.PlanReDate("ICS3U", 1, TheNextYearsDates(), new[] { "Unit 1, Day 2" }, new[] { 2 }));

        Assert.Contains("created: 2027-09-09", File.ReadAllText(ClassPath("Unit 1, Day 2")), StringComparison.Ordinal);
        Assert.Contains("created: 2027-09-07", File.ReadAllText(keyLinks), StringComparison.Ordinal);
    }

    /// <summary>The old class in the middle holds its day: a new class goes on the day after the last one.</summary>
    [Fact]
    public void AddingAClassNeverTakesAnOldClassesDay()
    {
        InAnOldEncoding(ClassPath("Unit 1, Day 2"));

        NewClass next = Assert.Single(Open().PlanAddNextClass("ICS3U", 1).Classes);
        IReadOnlyList<NewClass> several = Open().PlanAddClasses("ICS3U", 1, unit: 3, firstDay: 1, count: 2).Classes;

        Assert.Equal(("Unit 2, Day 2", new DateOnly(2026, 9, 14)), (next.Title, next.Date));
        Assert.Equal(new[] { new DateOnly(2026, 9, 14), new DateOnly(2026, 9, 16) }, several.Select(each => each.Date));
    }

    [Fact]
    public void GettingReadyForTheStartOfTheYearLeavesAnOldClassOutAndHidesTheRest()
    {
        byte[] before = InAnOldEncoding(ClassPath("Unit 1, Day 2"));
        var workspace = Open();

        StartOfYearOutcome outcome = workspace.PrepareForStartOfYear("ICS3U", 1, workspace.PlanStartOfYear("ICS3U", 1).Code, StartOfYearAskedFrom.TheAssistant);

        Assert.True(outcome.Changed, outcome.Message);
        Assert.Equal(before, File.ReadAllBytes(ClassPath("Unit 1, Day 2")));
        Assert.True(PageFrontmatter.IsDraft(File.ReadAllText(ClassPath("Unit 2, Day 1")), 1), "the class after the old one was not hidden");
    }

    private static LinksChecklistRow Row(string place, string group) =>
        new(place, group, true, Array.Empty<string>(), Path.GetFileName(place));

    /// <summary>The sheet has no row for the old page, a ticked class goes without it, and the other page ticked goes.</summary>
    [Fact]
    public void TheLinksChecklistLeavesAnOldPageOutAndPublishesTheRest()
    {
        byte[] before = AHiddenOldPageThatAHiddenClassLinksTo();
        string arrays = Path.Combine(CourseFolder, "Concepts", "Arrays.md");
        File.WriteAllText(arrays, "---\ntitle: Arrays\npublishForSection1: false\n---\nBody.\n");
        var workspace = Open();
        LinksChecklistSheet sheet = workspace.OpenLinksChecklist(new LinksChecklistOffer("ICS3U", 1, "build-1", new[]
        {
            Row("section1/All Classes/Unit 2, Day 1", LinksChecklist.ClassGroup),
            Row("Concepts/Loops", LinksChecklist.NotReachedGroup),
            Row("Concepts/Arrays", LinksChecklist.NotReachedGroup),
        }));

        workspace.PublishAndRemember(sheet);

        Assert.DoesNotContain(sheet.Rows, row => row.Place == "Concepts/Loops");
        Assert.Equal(before, File.ReadAllBytes(Loops));
        Assert.Contains("publish: true", File.ReadAllText(ClassPath("Unit 2, Day 1")), StringComparison.Ordinal);
        Assert.Contains("publishForSection1: true", File.ReadAllText(arrays), StringComparison.Ordinal);
    }

    /// <summary>Refused at the plan, before a copy of the course is saved.</summary>
    [Fact]
    public void CurriculumMentionsForAnOldPageAreRefusedAtThePlan()
    {
        InAnOldEncoding(Loops);

        AssistRefusal refusal = Assert.Throws<AssistRefusal>(() => Open().PlanCurriculumMentions("ICS3U", 1, "Loops", new[] { "A1.1" }));

        Assert.Equal("“Loops” could not be read, so nothing was changed.", refusal.Message);
    }

    /// <summary>A new section's copy of an old page keeps every byte of it.</summary>
    [Fact]
    public void AddingASectionCopiesAnOldPageAsItIs()
    {
        byte[] before = InAnOldEncoding(FrontPage);

        Assert.Equal(before, SectionAdder.ReplicatedMarkdown(FrontPage, "index.md", TheCourse(), 2, "2026-09-09T07:00:00.000-0400"));
    }

    [Fact]
    public void RestoringACourseLeavesAnOldPagesLinkToARenamedPicture()
    {
        File.WriteAllText(Loops, "---\ntitle: Loops\n---\n![[graph: unit 2.png]]\n");
        byte[] before = InAnOldEncoding(Loops);
        string other = Path.Combine(CourseFolder, "Concepts", "Arrays.md");
        File.WriteAllText(other, "---\ntitle: Arrays\n---\n![[graph: unit 2.png]]\n");
        var pictureNames = new PictureNamesWindowsAllows();
        pictureNames.Landed("Media/graph: unit 2.png", CourseFolder, isFolder: false);

        pictureNames.ChangeThePagesAndNote(CourseFolder, "ICS3U");

        Assert.Equal(before, File.ReadAllBytes(Loops));
        Assert.Contains("graph- unit 2.png", File.ReadAllText(other), StringComparison.Ordinal);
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

        byte[] loops = File.ReadAllBytes(Loops);
        byte[] arrays = File.ReadAllBytes(madeSince);

        Assert.Empty(CourseRestorer.PlanPerSectionKeysFromTheMenu(1, "ICS3U", CourseFolder, payload).Pages);
        Assert.Empty(CourseRestorer.PlanPerSectionKeysForTheAssistant(1, CourseFolder, payload).Pages);
        CourseRestorer.RestorePerSectionKeysFromTheMenu(1, CourseFolder, payload);
        Assert.Equal(loops, File.ReadAllBytes(Loops));
        Assert.Equal(arrays, File.ReadAllBytes(madeSince));
        CourseRestorer.RestorePerSectionKeys(1, CourseFolder, payload);
        Assert.Equal(loops, File.ReadAllBytes(Loops));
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

    /// <summary>No question about a front page that could not be changed; one already asked is answered as no longer there.</summary>
    [Fact]
    public void ShowOnFrontPageIsNotOfferedAndLeavesThePageAlone()
    {
        string folder = Path.Combine(_root, "wf");
        WindowsActionsOnTheMacFixture.Lay(folder, WindowsActionsOnTheMacFixture.Recorded("showTodaysClassOnTheFrontPage"));
        string frontPage = UndoDoor.FullPath(folder, "courses/ICS3U/section1/index.md");
        var workspace = new AssistWorkspace(folder, new FakeLauncher())
        {
            Surface = AssistSurface.Menu,
            UndoList = new UndoForThisProcess(Path.Combine(_root, "state", "undo"), null),
        };
        var morning = new DateOnly(2026, 9, 30);
        TodaysClassOnTheFrontPage.Offering asked = workspace.TodaysClassOffer("ICS3U", 1, morning)
            ?? throw new InvalidOperationException("the morning offers nothing");
        byte[] before = [.. File.ReadAllBytes(frontPage), (byte)'C', (byte)'a', (byte)'f', 0xE9, (byte)'\n'];
        File.WriteAllBytes(frontPage, before);

        Assert.Null(workspace.TodaysClassOffer("ICS3U", 1, morning));
        var outcome = workspace.ShowTodaysClass("ICS3U", 1, morning, asked);

        Assert.IsType<TodaysClassOnTheFrontPage.Outcome.NoLongerOffered>(outcome);
        Assert.Equal(before, File.ReadAllBytes(frontPage));
    }
}
