using System.Text;
using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Tests;

/// <summary>
/// A page kept by Undo is never listed where a teacher or an assistant chooses
/// pages, and is never counted as a class (#1068, ruling 218.3). The rule and
/// its cases are <c>shared-rules.json</c>,
/// <c>keptByUndoOffTheWebsite.notListedAsAPage</c>. Today's class has its own
/// three cases in <see cref="TodaysClassContractTests"/>, and copying a page to
/// another course two in <see cref="CopyAPageTests"/>. The mac's counterpart is
/// <c>KeptPagesNotListedTests</c>.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class KeptPagesNotListedTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("kept-not-listed").FullName;
    private static readonly DateOnly Today = new(2026, 9, 8);

    private static JsonNode Rule =>
        ContractLoader.LoadJson("shared-rules.json")["keptByUndoOffTheWebsite"]!["notListedAsAPage"]!;

    public KeptPagesNotListedTests()
    {
        File.WriteAllText(Path.Combine(_folder, "preview.ps1"), "# marker");
        File.WriteAllText(Path.Combine(_folder, "deploy.ps1"), "# marker");
        Directory.CreateDirectory(Path.Combine(CourseDirectory, "section1", "All Classes"));
        Directory.CreateDirectory(Path.Combine(CourseDirectory, "Concepts"));
        File.WriteAllText(Path.Combine(CourseDirectory, "course_config.json"), """
            { "course_code": "ICS3U", "course_name": "Computer Science", "deploy_target": "netlify",
              "num_sections": 1, "shared_folders": ["Concepts"], "per_section_folders": ["All Classes"],
              "per_section_files": [], "section_numbers": [1] }
            """);
        ActivityTrail.SetCustomLogPathForTesting(Path.Combine(_folder, "trail.txt"));
    }

    public void Dispose()
    {
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        try { Directory.Delete(_folder, recursive: true); } catch { }
    }

    private string CourseDirectory => Path.Combine(_folder, "courses", "ICS3U");

    private AssistWorkspace Open() =>
        new(_folder, new FakeLauncher(), undo: new UndoHistory()) { Today = () => Today };

    private string FullPath(string place) => Path.Combine(CourseDirectory, place.Replace('/', Path.DirectorySeparatorChar));

    private string Write(string place, bool publish, string date = "2026-09-08", string body = "Words.")
    {
        string full = FullPath(place);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full,
            $"---\npublish: {(publish ? "true" : "false")}\ncreated: {date}T07:00:00.000-0400\n---\n{body}\n", new UTF8Encoding(false));
        return full;
    }

    private const string KeptBesideItsOriginal = "section1/All Classes/Unit 1, Day 2 (kept by Undo).md";
    private const string InAKeptFolder = "section1/All Classes/Unit 1 (kept by Undo)/Unit 1, Day 3.md";
    private const string KeptAndShared = "Concepts/Loops (kept by Undo).md";

    /// <summary>Unit 1's first two days, and three kept pages: beside its original, inside a kept folder, and shared.</summary>
    private void WriteTheUnit(bool publish)
    {
        Write("section1/All Classes/Unit 1, Day 1.md", publish, "2026-09-08");
        Write("section1/All Classes/Unit 1, Day 2.md", publish, "2026-09-10");
        Write("Concepts/Loops.md", publish);
        Write(KeptBesideItsOriginal, publish, "2026-09-10");
        Write(InAKeptFolder, publish, "2026-09-15");
        Write(KeptAndShared, publish);
    }

    private string TheKeptPages() =>
        File.ReadAllText(FullPath(KeptBesideItsOriginal)) + File.ReadAllText(FullPath(InAKeptFolder)) + File.ReadAllText(FullPath(KeptAndShared));

    [Fact]
    public void EveryCaseIsListedAsTheContractSays()
    {
        JsonArray cases = Rule["cases"]!.AsArray();
        Assert.True(cases.Count >= 11, $"notListedAsAPage lost cases: {cases.Count}");
        foreach (JsonNode? one in cases)
        {
            string place = one!["path"]!.ToString();
            bool listed = one["listed"]!.GetValue<bool>(), aClass = one["aClass"]!.GetValue<bool>();
            string full = Write(place, publish: true);
            var workspace = Open();
            var course = workspace.Course("ICS3U");

            Assert.True(listed == (workspace.Pages(course, 1).Count == 1), $"listed: {place}");
            Assert.True(aClass == (workspace.ClassPages(course, 1).Count == 1), $"a class: {place}");
            Assert.True(aClass == (ClassesDatedLater.ClassPages(course, 1).Count == 1), $"a class dated later: {place}");
            Assert.True(aClass == SectionVerbs.AddClassFacts(course, 1).HasAClassPage, $"a class to copy: {place}");
            Assert.True(listed == (LinkGraph.Build(course, 1).Pages.Count() == 1), $"the section check: {place}");
            Assert.True(PagePaths.MarkdownPages(course.DirectoryPath, 1).Count == 1,
                        $"the walk that puts links right must still see {place}");
            File.Delete(full);
        }
    }

    /// <summary>
    /// Publish Pages… and Hide Pages…: no row for a kept page, the unit's box
    /// counts and ticks its own classes only, and the unit to open is judged
    /// without one (#900).
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PublishPagesAndHidePagesOfferNoKeptPage(bool publishing)
    {
        WriteTheUnit(publish: !publishing);
        var found = Open().PagesToTick("ICS3U", 1, publishing);
        string[] classes = { "section1/All Classes/Unit 1, Day 1", "section1/All Classes/Unit 1, Day 2" };
        Assert.Equal(classes.Append("Concepts/Loops"), found.Offered.Select(page => page.Name));
        Assert.Equal(classes, found.Classes.Select(page => page.Name).OrderBy(name => name, StringComparer.Ordinal));

        var choice = new PageTickChoice(found.Offered, found.Classes, ClassPageNaming.Standard, ClassNoun.Class, "ICS3U", Today);
        var unit = PageTickTree.RowId.Group(PageTickTree.UnitKey(1));
        choice.PressGroup(unit);
        Assert.Equal(classes, choice.NamesToSend);
        Assert.Equal(AssistWording.MenuPageGroupTickedCount(2, 2), choice.CountLine(unit));
        Assert.DoesNotContain(PageTickTree.InOrder(choice.EveryRow), row => row.Row.Title.Contains("kept by Undo"));
    }

    [Fact]
    public void MakeRoomOffersNoKeptPage()
    {
        WriteTheUnit(publish: true);
        Assert.Equal(new[] { "Unit 1, Day 1", "Unit 1, Day 2" },
                     Open().ClassesToMakeRoomBefore("ICS3U", 1).Select(row => row.Title));
    }

    /// <summary>By name or by place: the ordinary answer for a page that is not there, never the How I Teach sentence.</summary>
    [Theory]
    [InlineData("Unit 1, Day 2 (kept by Undo)")]
    [InlineData("section1/All Classes/Unit 1, Day 2 (kept by Undo)")]
    [InlineData("courses/ICS3U/section1/All Classes/Unit 1, Day 2 (kept by Undo).md")]
    public void AKeptPageAskedForByNameIsNotFound(string name)
    {
        WriteTheUnit(publish: false);
        string before = TheKeptPages();
        var workspace = Open();

        var one = Assert.Throws<AssistRefusal>(() => workspace.Page(workspace.Course("ICS3U"), 1, name));
        Assert.Equal($"There’s no page called “{name}” in ICS3U Section 1.", one.Message);
        foreach (bool draft in new[] { false, true })
        {
            var refusal = Assert.Throws<AssistRefusal>(() => workspace.PlanPublish("ICS3U", 1, new[] { name }, draft: draft));
            Assert.Equal(AssistWording.NoPageCalled("ICS3U", "1", name), refusal.Message);
        }
        Assert.Equal(before, TheKeptPages());
    }

    /// <summary>
    /// The contract's names, the ordinary Day 2 standing beside a kept one and
    /// a second inside a kept folder: publish and hide answer that there is no
    /// such page, and never act on the ordinary one.
    /// </summary>
    [Fact]
    public void AKeptPagesPlaceNeverMeansTheOrdinaryPageOfThatName()
    {
        JsonArray cases = Rule["askedForByNameCases"]!.AsArray();
        Assert.True(cases.Count >= 4, $"askedForByNameCases lost cases: {cases.Count}");
        WriteTheUnit(publish: false);
        Write("section1/All Classes/Unit 1 (kept by Undo)/Unit 1, Day 2.md", publish: false);
        var asked = cases.Select(one => one!["asked"]!.ToString()).ToList();
        // Windows also reads a place from the working folder, with its ending or without.
        asked.Add("courses/ICS3U/section1/All Classes/Unit 1 (kept by Undo)/Unit 1, Day 2");
        asked.Add("section1\\All Classes\\Unit 1 (kept by Undo)\\Unit 1, Day 2.md");
        var workspace = Open();
        foreach (string name in asked)
            foreach (bool draft in new[] { false, true })
            {
                var refusal = Assert.Throws<AssistRefusal>(() => workspace.PlanPublish("ICS3U", 1, new[] { name }, draft: draft));
                Assert.Equal(AssistWording.NoPageCalled("ICS3U", "1", name), refusal.Message);
            }
        // The ordinary page is still found by its own place.
        Assert.Equal("courses/ICS3U/section1/All Classes/Unit 1, Day 2.md",
                     Assert.Single(workspace.PlanPublish("ICS3U", 1, new[] { "section1/All Classes/Unit 1, Day 2" }, draft: false).Changes)
                           .Page.RelativePath.Replace('\\', '/'));
    }

    /// <summary>The page or unit offered as an example is never one Undo kept, though its number is the lowest.</summary>
    [Fact]
    public void TheExampleOfWhichPagesIsNeverAKeptPage()
    {
        Write("section1/All Classes/Unit 1 (kept by Undo)/Unit 1, Day 1.md", publish: false);
        Write("section1/All Classes/Unit 2, Day 1.md", publish: false);

        var refusal = Assert.Throws<AssistRefusal>(() => Open().PlanPublish("ICS3U", 1, new[] { "all" }, draft: false));

        Assert.Equal(AssistWording.EveryPageIsNotAPageToPublish("Publish Unit 2"), refusal.Message);
    }

    /// <summary>A kept page titled "All" does not make "all" the name of a page.</summary>
    [Fact]
    public void AKeptPageCalledAllIsNotAPageCalledAll()
    {
        Write("section1/All Classes/Unit 2, Day 1.md", publish: false);
        Write("Concepts (kept by Undo)/All.md", publish: false);

        var refusal = Assert.Throws<AssistRefusal>(() => Open().PlanPublish("ICS3U", 1, new[] { "all" }, draft: false));

        Assert.Equal(AssistWording.EveryPageIsNotAPageToPublish("Publish Unit 2"), refusal.Message);
    }

    /// <summary>The links checklist: a kept page of the same name gives the ordinary one no folder after its name.</summary>
    [Fact]
    public void TheLinksChecklistNamesAPageAsIfNoKeptOneWereThere()
    {
        Write("Concepts/Loops.md", publish: false);
        Write("Concepts (kept by Undo)/Loops.md", publish: false);
        var row = new LinksChecklistRow("Concepts/Loops", LinksChecklist.NotReachedGroup, true,
                                        Array.Empty<string>(), "Loops", null, null, null);

        var sheet = Open().OpenLinksChecklist(new LinksChecklistOffer("ICS3U", 1, "build-1", new[] { row }));

        Assert.Equal("Loops", sheet.RowTitles[LinksChecklist.Key("Concepts/Loops")]);
    }

    /// <summary>A link written with its folder does not lead into a folder Undo kept.</summary>
    [Fact]
    public void ALinkWithItsFolderDoesNotLeadToAKeptPage()
    {
        Write("Concepts (kept by Undo)/Loops.md", publish: false);

        var found = Assert.Single(WikiLinks.Resolve(WikiLinks.PageLinks("Read [[Concepts (kept by Undo)/Loops]]."), CourseDirectory, 1));

        Assert.Equal(LinkOutcome.NotFound, found.Outcome);
    }

    [Fact]
    public async Task AWholeUnitLeavesItsKeptPagesAlone()
    {
        WriteTheUnit(publish: false);
        Write("section1/index.md", publish: true, "2026-09-08", "# Most Recent Class\n![[Unit 1, Day 1]]");
        string before = TheKeptPages();
        var workspace = Open();

        Assert.Equal(2, workspace.PlanWholeUnit("ICS3U", 1, 1, publishing: true).MovingCount);
        var result = await workspace.ApplyWholeUnit("ICS3U", 1, 1, publishing: true, preview: false);

        Assert.True(result.Succeeded, result.Message);
        Assert.Contains("publish: true", File.ReadAllText(FullPath("section1/All Classes/Unit 1, Day 2.md")));
        Assert.Equal(before, TheKeptPages());
    }

    /// <summary>A link follows to the course's own page, though a kept folder holds one of the same name.</summary>
    [Fact]
    public void ALinkIsNeverMadeToFitTwoPagesByAKeptOne()
    {
        Write("section1/All Classes/Unit 1, Day 1.md", publish: false, body: "Read [[Loops]].");
        Write("Concepts/Loops.md", publish: false);
        Write("Concepts (kept by Undo)/Loops.md", publish: false);

        var plan = Open().PlanPublish("ICS3U", 1, new[] { "Unit 1, Day 1" }, draft: false);

        Assert.Contains(plan.Pages, page => page.RelativePath.Replace('\\', '/') == "courses/ICS3U/Concepts/Loops.md");
        Assert.Empty(plan.Problems);
    }

    /// <summary>
    /// Making room renames the classes only; a link in a kept page, and one on
    /// the How I Teach page, still follows the class it names (both rules'
    /// <c>notNarrowed</c>).
    /// </summary>
    [Fact]
    public void MakingRoomLeavesAKeptPageWhereItIsAndPutsItsLinkRight()
    {
        WriteTheUnit(publish: false);
        Write(InAKeptFolder, publish: false, "2026-09-15", "After [[Unit 1, Day 2]].");
        string howITeach = FullPath("How I Teach.md");
        File.WriteAllText(howITeach, "I start with [[Unit 1, Day 2]].\n");
        var workspace = Open();
        workspace.RememberTimetable("ICS3U", 1,
            new[] { 8, 10, 15, 17, 22 }.Select(day => new DateOnly(2026, 9, day)), "timetable.xlsx, block H", Today);

        var plan = workspace.PlanInsertClasses("ICS3U", 1, unit: 1, atDay: 2, count: 1);
        Assert.Equal(2, plan.LinksToRewrite);
        var result = workspace.ApplyInsertClasses(plan);

        Assert.True(result.Succeeded, result.Message);
        string kept = File.ReadAllText(FullPath(InAKeptFolder));
        Assert.Contains("[[Unit 1, Day 3]]", kept);
        Assert.Contains("created: 2026-09-15", kept);
        Assert.Contains("[[Unit 1, Day 3]]", File.ReadAllText(howITeach));
        Assert.True(File.Exists(FullPath("section1/All Classes/Unit 1, Day 3.md")), "the class did not move along");
        Assert.True(File.Exists(FullPath(KeptBesideItsOriginal)), "the kept page was moved");
    }
}
