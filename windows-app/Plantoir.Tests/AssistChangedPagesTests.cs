using System.Text.Json.Nodes;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Mcp;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// The pages an assistant published or hid are all named: one in the sentence,
/// more in a table under it (#1001, ruling 304.11), as
/// <c>class-planning.json</c> → <c>pagesAnAssistantChanged</c> says. The Mac's
/// is <c>AssistChangedPagesTests.swift</c>.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class AssistChangedPagesTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private const string Code = "ICS3U";
    private readonly string _folder = Directory.CreateTempSubdirectory("plantoir-1001-pages").FullName;

    // ---- Computed properties -------------------------------------------------------

    private static JsonNode Rule => ContractLoader.LoadJson("class-planning.json")["pagesAnAssistantChanged"]!;
    private static Progress<ProgressNotificationValue> NoProgress => new(_ => { });
    private static List<string> DaysOneToThree =>
        ["Unit 1, Day 1|section1/All Classes", "Unit 1, Day 2|section1/All Classes", "Unit 1, Day 3|section1/All Classes"];

    // ---- Initializer ---------------------------------------------------------------

    public AssistChangedPagesTests()
    {
        CourseActivity.Reset();
        File.WriteAllText(Path.Combine(_folder, "preview.ps1"), "# marker");
        File.WriteAllText(Path.Combine(_folder, "deploy.ps1"), "# marker");
        Directory.CreateDirectory(Path.Combine(_folder, "courses", Code));
        File.WriteAllText(Path.Combine(_folder, "courses", Code, "course_config.json"), """
            {"course_code": "ICS3U", "course_name": "A course", "num_sections": 1, "section_numbers": [1],
             "shared_folders": ["Concepts"], "per_section_folders": ["All Classes"], "per_section_files": [], "unit_word": "Unit",
             "deploy_target": "netlify", "deploy_folder_path": ""}
            """);
        Page("section1/All Classes/Unit 1, Day 1", "2026-09-08", "See [[Parabolas]].");
        Page("section1/All Classes/Unit 1, Day 2", "2026-09-10", "Body.");
        Page("section1/All Classes/Unit 1, Day 3", "2026-09-14", "Body.");
        Page("Concepts/Parabolas", "2026-09-01", "Body.");
    }

    public void Dispose()
    {
        CourseActivity.Reset();
        try { Directory.Delete(_folder, recursive: true); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    // ---- Helpers ---------------------------------------------------------------------

    private void Page(string place, string date, string body)
    {
        string file = Path.Combine(_folder, "courses", Code, place.Replace('/', Path.DirectorySeparatorChar) + ".md");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, $"---\npublish: false\ncreated: {date}T07:00:00.000-0400\n---\n{body}\n");
    }

    private PlantoirTools Tools(AssistSurface surface = AssistSurface.LocalWindow) =>
        new(new AssistWorkspace(_folder, new FakeLauncher()) { Surface = surface });

    private static AssistToolAnswer Read(CallToolResult result) => AssistToolAnswer.FromResult(result.Detail(), result.Meta);

    private static List<string> Cells(IEnumerable<AssistChangedPages.Row> rows) => [.. rows.Select(row => $"{row.Title}|{row.Folder}")];

    // ---- The contract ------------------------------------------------------------------

    [Fact]
    public void EveryCaseIsTheContracts()
    {
        JsonArray cases = Rule["cases"]!.AsArray();
        Assert.Equal(10, cases.Count);
        foreach (JsonNode? item in cases)
        {
            string name = item!["name"]!.ToString();
            var pages = new AssistChangedPages(item["pages"]!.AsArray().Select(page => new AssistChangedPages.Page(
                page!["title"]!.ToString(), page["folder"]!.ToString(), page["becauseLinked"]!.GetValue<bool>())));
            bool publishing = item["change"]!.ToString() == "published";
            string said = item["asked"]?.ToString() switch
            {
                null => pages.Sentence(publishing),
                "unit" => pages.Sentence(publishing, whenSeveral: publishing
                    ? AssistWording.AWholeUnitWasPublished("Unit 4") : AssistWording.AWholeUnitWasHidden("Unit 4")),
                "day" => pages.Sentence(publishing, whenSeveral: AssistWording.PublishedTheClassesOn(1, "2026-09-14")),
                string other => throw new Xunit.Sdk.XunitException($"{name}: asked \"{other}\" is not known here"),
            };
            Assert.True(item["expectSentence"]!.ToString() == said, $"{name}: {said}");
            Assert.True(item["expectRows"]!.AsArray().Select(row => $"{row![0]}|{row[1]}").SequenceEqual(Cells(pages.RowsToShow)),
                $"{name}: {string.Join("; ", Cells(pages.RowsToShow))}");
        }
    }

    [Fact]
    public void TheTableScrollsPastTheContractsRows() =>
        Assert.Equal(Rule["mostRowsShown"]!["windows"]!.GetValue<int>(), AssistChangedPages.MostRowsShown);

    // ---- What an answer carries --------------------------------------------------------

    [Fact]
    public async Task PublishingSeveralPagesListsEveryOneLinkedPagesToo()
    {
        AssistToolAnswer answer = Read(await Tools().PublishPages(Code, 1, NoProgress, default, ["Unit 1, Day 2", "Unit 1, Day 1"], preview: false));
        Assert.Equal("Published 3 pages.", answer.Summary);
        Assert.Equal(["Unit 1, Day 1|section1/All Classes", "Unit 1, Day 2|section1/All Classes", "Parabolas|Concepts"], Cells(answer.ChangedPages));
    }

    [Fact]
    public async Task OnePageIsNamedWithNoTable()
    {
        AssistToolAnswer published = Read(await Tools().PublishPages(Code, 1, NoProgress, default, ["Unit 1, Day 2"], preview: false));
        Assert.Equal("Published “Unit 1, Day 2”.", published.Summary);
        Assert.Empty(published.ChangedPages);
        AssistToolAnswer hidden = Read(await Tools().UnpublishPages(Code, 1, NoProgress, default, ["Unit 1, Day 2"]));
        Assert.Equal("“Unit 1, Day 2” is now hidden.", hidden.Summary);
        Assert.Empty(hidden.ChangedPages);
    }

    [Fact]
    public async Task AWholeUnitListsEveryPage()
    {
        File.WriteAllText(Path.Combine(_folder, "courses", Code, "section1", "All Classes", "Unit 1, Day 1.md"),
            "---\npublish: false\ncreated: 2026-09-08T07:00:00.000-0400\n---\nBody.\n");
        AssistToolAnswer answer = Read(await Tools().PublishPages(Code, 1, NoProgress, default, ["Unit 1"], preview: false));
        Assert.Equal(DaysOneToThree, Cells(answer.ChangedPages));
    }

    /// <summary>
    /// A whole unit or a day's class that wrote one page names it (ruling
    /// 321.1), by the pages written and never the classes. The Section menu
    /// keeps its own sentence. MUST FAIL with the unit named, or the date given,
    /// for one page.
    /// </summary>
    [Fact]
    public async Task AUnitOrADayWithOnePageNamesThePage()
    {
        PlantoirTools tools = Tools();
        AssistToolAnswer day = Read(await tools.PublishClassOn(Code, 1, "2026-09-10", NoProgress, default, preview: false));
        Assert.Equal("Published “Unit 1, Day 2”.", day.Summary);
        AssistToolAnswer hidden = Read(await tools.UnpublishPages(Code, 1, NoProgress, default, ["Unit 1"]));
        Assert.Equal("“Unit 1, Day 2” is now hidden.", hidden.Summary);
        AssistToolAnswer withALink = Read(await tools.PublishClassOn(Code, 1, "2026-09-08", NoProgress, default, preview: false));
        Assert.Equal("Published the class on 2026-09-08.", withALink.Summary);
        await tools.PublishPages(Code, 1, NoProgress, default, ["Unit 1, Day 3"], preview: false);
        AssistToolAnswer unit = Read(await tools.PublishPages(Code, 1, NoProgress, default, ["Unit 1"], preview: false));
        Assert.Equal("Published “Unit 1, Day 2”.", unit.Summary);
        Assert.Empty(unit.ChangedPages);
        await tools.UnpublishPages(Code, 1, NoProgress, default, ["Unit 1, Day 3"]);
        AssistToolAnswer menu = Read(await Tools(AssistSurface.Menu).PublishClassOn(Code, 1, "2026-09-14", NoProgress, default, preview: false));
        Assert.Equal("Published the class on 2026-09-14.", menu.Summary);
    }

    /// <summary>The Section menu showed its table before Go, so its answer counts and carries none.</summary>
    [Fact]
    public async Task TheMenuCountsAndCarriesNoTable()
    {
        AssistToolAnswer one = Read(await Tools(AssistSurface.Menu).PublishPages(Code, 1, NoProgress, default, ["Unit 1, Day 2"], preview: false));
        Assert.Equal("Published 1 page.", one.Summary);
        AssistToolAnswer more = Read(await Tools(AssistSurface.Menu).PublishPages(Code, 1, NoProgress, default, ["Unit 1, Day 1", "Unit 1, Day 3"], preview: false));
        Assert.Equal("Published 3 pages.", more.Summary);
        Assert.Empty(more.ChangedPages);
    }

    /// <summary>The rows cross from the server whole, and anything else there is no table.</summary>
    [Fact]
    public void TheRowsCrossFromTheServer()
    {
        var pages = new AssistChangedPages([new("Unit 1, Day 1", "section1/All Classes", false), new("Parabolas", "Concepts", true)]);
        JsonNode sent = JsonNode.Parse(pages.ToJson().ToJsonString())!;
        Assert.Equal(["Unit 1, Day 1|section1/All Classes", "Parabolas|Concepts"], Cells(AssistChangedPages.RowsFromJson(sent)));
        Assert.Empty(AssistChangedPages.RowsFromJson(null));
        Assert.Empty(AssistChangedPages.RowsFromJson(JsonNode.Parse("""[{"title": 3, "folder": "Concepts"}]""")));
    }

    /// <summary>The window draws them with the house's one table of pages.</summary>
    [Fact]
    public void TheWindowDrawsThemWithThePageListTable()
    {
        string source = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "AssistWindow.xaml.cs"));
        Assert.Contains("SayALine(line);", source);
        Assert.Contains("\"assistChangedPages\", [AssistWording.MenuPlanPageColumn, AssistWording.MenuPlanFolderColumn]", source);
        Assert.Contains("AddCard(Speaker(line.Speaker), body, table.Table);", source);
    }
}
