using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Plantoir.Core.Assist;
using Plantoir.Core.Catalogs;
using Plantoir.Core.Models;
using Plantoir.Mcp;

namespace Plantoir.Tests;

/// <summary>
/// Round 43 rulings 52 and 84: while a course has no name, every place that
/// shows or searches its name uses the title looked up for its code, else the
/// code (<c>course-management.json</c> → <c>defaultCourseName.whenEmptied</c>).
/// What the file keeps is <c>SettingsAutosaveTests</c>'; the boxes are
/// <c>CourseSettingsAutosaveUiTests</c>' and <c>NewCourseWizardUiTests</c>'.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class CourseNameShownTests : IDisposable
{
    // ---- Stored properties -----------------------------------------------------------

    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"plantoir-name-{Guid.NewGuid():N}");

    // ---- Computed properties -------------------------------------------------------------

    private static JsonArray Cases =>
        ContractLoader.LoadJson("course-management.json")["defaultCourseName"]!["whenEmptied"]!["cases"]!.AsArray();

    // ---- Functions -----------------------------------------------------------------------

    public void Dispose()
    {
        try { Directory.Delete(_folder, recursive: true); } catch { }
    }

    /// <summary>A course on disk; <paramref name="name"/> null writes no <c>course_name</c> at all.</summary>
    private Course Make(string code, string? name, string more = "")
    {
        string directory = Path.Combine(_folder, "courses", code);
        Directory.CreateDirectory(directory);
        string named = name is null ? "" : $"\"course_name\": {JsonValue.Create(name)!.ToJsonString()}, ";
        string shownCode = code.Split('-')[0];
        File.WriteAllText(Path.Combine(directory, "course_config.json"),
            $"{{\"course_code\": \"{shownCode}\", {named}\"section_numbers\": [1, 2], \"num_sections\": 2{more}}}");
        return new Course(code, directory, CourseConfiguration.Load(Path.Combine(directory, "course_config.json")));
    }

    [Fact]
    public void TheNameShownIsTheContracts()
    {
        Assert.NotEmpty(Cases);
        var wrong = new List<string>();
        foreach (JsonNode? one in Cases)
        {
            string shown = Make(one!["code"]!.ToString(), one["kept"]!.ToString()).Configuration.ShownCourseName;
            if (shown != one["expect"]!.ToString()) wrong.Add($"{one.ToJsonString()}: \"{shown}\"");
        }
        Assert.True(wrong.Count == 0, string.Join(" | ", wrong));
    }

    /// <summary>No <c>course_name</c>, spaces and control characters are all no name.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    [InlineData("\n\t\u0000")]
    [InlineData("\u202E")]
    public void AnAbsentOrBlankNameIsNoName(string? name) =>
        Assert.Equal("Intro to Comp Sci", Make("ICS3U", name).Configuration.ShownCourseName);

    [Fact]
    public void TheSidebarsFilterFindsACourseByTheNameShown()
    {
        List<Course> courses = [Make("ICS3U", ""), Make("MCR3U", "Functions")];
        Assert.Equal(["ICS3U"], Workspace.Filter(courses, "comp sci").ConvertAll(course => course.Code));
    }

    [Fact]
    public void ANewSectionsFrontPageIsTitledWithTheNameShown() =>
        Assert.EndsWith("Intro to Comp Sci, Section 3", SectionAdder.SectionTitle(Make("ICS3U", ""), 3));

    [Fact]
    public void AFrontPagePutBackIsTitledWithTheNameShown()
    {
        Course course = Make("ICS3U", "");
        Directory.CreateDirectory(course.SectionDirectory(1));
        Assert.Equal(SiteHealthRepair.Result.Restored, SiteHealthRepair.RestoreIndex(1, course));
        Assert.Contains("title: Intro to Comp Sci\n", File.ReadAllText(Path.Combine(course.SectionDirectory(1), "index.md")));
    }

    [Fact]
    public void AnAssistantIsToldTheNameShownOfALiveCourseAndOfOneKeptForReference()
    {
        Make("ICS3U", "");
        Make("CODING", "");
        File.WriteAllText(Path.Combine(_folder, Workspace.MarkerLauncher), "");
        Make("ICS4U-2025", "", ", \"kept_for_reference\": true, \"reference_school_year\": 2025");
        string said = new PlantoirTools(new AssistWorkspace(_folder, new FakeLauncher())).ListCourses();
        Assert.Contains("ICS3U — Intro to Comp Sci", said);
        Assert.Contains("CODING — CODING", said);
        Assert.Contains("ICS4U-2025 — " + CourseNameCatalog.Load(ContractLoader.GetSupportPath("ontario_secondary_courses.json")).DefaultName("ICS4U"), said);
        Assert.Contains("kept for reference", said);
    }

    /// <summary>In the list to import, a course with no name has the name shown; one whose settings cannot be read has only its folder's.</summary>
    [Fact]
    public void ACourseToImportIsListedByTheNameShown()
    {
        Make("ICS3U", "");
        Make("MCR3U", "Functions");
        string broken = Path.Combine(_folder, "courses", "SPH4U");
        Directory.CreateDirectory(broken);
        File.WriteAllText(Path.Combine(broken, "course_config.json"), "{ not JSON");
        var listed = new List<string>();
        var codes = new List<string>();
        var names = new List<string?>();
        foreach (var course in ReferenceImport.CoursesIn(Path.Combine(_folder, "courses"), new DateOnly(2026, 12, 23)))
        {
            listed.Add(course.ListedAs);
            codes.Add(course.CodeShown);
            names.Add(course.NameUnderItsCode);
        }
        // On screen the code is on a line of its own and the name is under it
        // (ruling 284.2); a screen reader hears the two together.
        Assert.Equal(["ICS3U", "MCR3U", "SPH4U"], codes);
        Assert.Equal(["Intro to Comp Sci", "Functions", null], names);
        Assert.Equal(["ICS3U — Intro to Comp Sci", "MCR3U — Functions", "SPH4U"], listed);
    }

    /// <summary>Create Course is the default button with the name empty only for a known code.</summary>
    [Theory]
    [InlineData("", "ICS3U", true)]
    [InlineData("  ", " ics3u ", true)]
    [InlineData("", "CODING", false)]
    [InlineData("  ", "CODING", false)]
    [InlineData("Coding Club", "CODING", true)]
    public void ANewCoursesNameIsSettledByANameOrAKnownCode(string typed, string code, bool settled) =>
        Assert.Equal(settled, CourseConfiguration.NameIsSettled(typed, code,
            CourseNameCatalog.Load(ContractLoader.GetSupportPath("ontario_secondary_courses.json")).DefaultName));

    /// <summary>
    /// Every read of the name itself, by file or by line: the settings model,
    /// the box a teacher types it into, and the import's list, which shows the
    /// name shown beside the one it keeps.
    /// Anything else that reads it shows it, and must read the name shown.
    /// </summary>
    [Fact]
    public void OnlyTheBoxAndTheFileReadTheNameItself()
    {
        var allowed = new HashSet<string> { "CourseConfiguration.cs", "OneLineText.cs" };
        var found = new List<string>();
        foreach (string project in new[] { "Plantoir", "Plantoir.Core", "Plantoir.Mcp" })
        {
            string root = Path.Combine(ContractLoader.RepositoryRoot, "windows-app", project);
            foreach (string file in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
            {
                string relative = Path.GetRelativePath(root, file);
                if (relative.StartsWith("obj") || relative.StartsWith("bin") || allowed.Contains(Path.GetFileName(file))) continue;
                foreach (string line in File.ReadAllLines(file))
                {
                    if (Regex.IsMatch(line, @"\.CourseName\b") && !line.Contains("string NameInItsBox()")
                        && !line.Contains("new FoundCourse(folderName, code, configuration.CourseName,")
                        && !line.Contains("v => Config.CourseName = v") && !line.Contains("OneLineText.CourseName(")) found.Add(relative + ": " + line.Trim());
                }
            }
        }
        Assert.True(found.Count == 0, string.Join(" | ", found));
    }
}
