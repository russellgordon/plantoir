using System.Text.Json.Nodes;
using Newtonsoft.Json.Linq;
using Plantoir.Core.Models;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// #1002 d: a year can hold a second reference copy of a course, and a teacher
/// reads it as "ICS3U 2" while its website stays ICS3U's
/// (<c>shared-rules.json → referenceCourses.copyNumber</c>). What an assistant
/// is told of it is in <see cref="ReferenceRefusalTests"/>, and the greeting's
/// list in <see cref="OutsideGreetingContractTests"/>.
/// </summary>
[Collection(ReferenceDiskCollection.Name)]
public class ReferenceCopyNumberTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("plantoir-copy-number").FullName;

    public void Dispose() => ReferenceFixtures.Remove(_root);

    private static JsonNode Rule => ContractLoader.LoadJson("shared-rules.json")["referenceCourses"]!;

    private static Course Kept(string folder, string code, int? copyNumber = null, int? year = 2025, bool kept = true)
    {
        var values = new JObject { ["course_code"] = code, ["kept_for_reference"] = kept, ["section_numbers"] = new JArray(1) };
        if (year is int startingYear) values["reference_school_year"] = startingYear;
        if (copyNumber is int number) values["reference_copy_number"] = number;
        return new Course(folder, Path.Combine(@"C:\x\courses", folder), CourseConfiguration.FromDictionary(values));
    }

    private static int? Number(JsonNode? node) => node?.GetValue<int>();

    private string WriteACourse(string folder, string settings)
    {
        string course = Path.Combine(_root, folder);
        Directory.CreateDirectory(Path.Combine(course, "section1"));
        File.WriteAllText(Path.Combine(course, "course_config.json"), settings);
        File.WriteAllText(Path.Combine(course, "section1", "index.md"), "# Section 1\n");
        return course;
    }

    private static JObject SettingsIn(string course) => JObject.Parse(File.ReadAllText(Path.Combine(course, "course_config.json")));

    // ---- The name ------------------------------------------------------------------

    /// <summary><c>copyNumber.shownCases</c>, from settings as they are read off the disk; the real code never holds the number.</summary>
    [Fact]
    public void EveryShownCaseHolds()
    {
        JsonArray cases = Rule["copyNumber"]!["shownCases"]!.AsArray();
        Assert.Equal(9, cases.Count);   // the README census counts them
        int index = 0;
        foreach (JsonNode? testCase in cases)
        {
            bool isKept = testCase!["keptForReference"]!.GetValue<bool>();
            string stored = testCase["stored"] is { } value ? $", \"reference_copy_number\": {value.ToJsonString()}" : "";
            string code = testCase["code"]!.ToString(), name = testCase["name"]!.ToString();
            string folder = isKept ? "ICS3U-2025" : "ICS3U";
            string directory = WriteACourse(Path.Combine("case" + index++, folder),
                $"{{\"course_code\": \"{code}\", \"section_numbers\": [1], \"kept_for_reference\": {(isKept ? "true" : "false")}{stored}}}");
            var course = new Course(folder, directory, CourseConfiguration.Load(Path.Combine(directory, "course_config.json")));

            string expected = testCase["expect"]!.ToString();
            Assert.True(expected == ReferenceCourse.ShownCode(course), $"{name}: {ReferenceCourse.ShownCode(course)}");
            Assert.True(code == ReferenceCourse.RealCode(course), $"{name}: {ReferenceCourse.RealCode(course)}");
            // The two readers that ask the disk, not the window's copy.
            string? onDisk = isKept ? expected : null;
            Assert.True(onDisk == ReferenceCourse.KeptOnDisk(directory), name);
            Assert.True(onDisk == CourseRestorer.ReadsAsKeptForReference(directory), name);
        }
    }

    [Fact]
    public void TheNumberIsReadWithTheYearAndWithNoRecordedCodeTheFolderIsShownAlone()
    {
        var today = new DateOnly(2026, 9, 20);
        Assert.Equal("ICS3U 2 \u00B7 2025\u201326", ReferenceCourse.NameWithYear(Kept("ICS3U-2025-2", "ICS3U", 2), today));
        Assert.Equal("ICS3U-2025-2", ReferenceCourse.ShownCode(Kept("ICS3U-2025-2", "", 2)));
        Assert.Equal("ICS3U-2025-2", ReferenceCourse.RealCode(Kept("ICS3U-2025-2", "", 2)));
    }

    // ---- The number ----------------------------------------------------------------

    /// <summary><c>copyNumber.givenCases</c>, a group a teacher makes (#827) included; its name stands for its id here.</summary>
    [Fact]
    public void EveryGivenCaseHolds()
    {
        JsonArray cases = Rule["copyNumber"]!["givenCases"]!.AsArray();
        Assert.Equal(8, cases.Count);   // the README census counts them
        var names = new List<string>();
        var failing = new List<string>();
        foreach (JsonNode? testCase in cases)
        {
            var shelf = new List<ReferenceCourse.Shelved>();
            foreach (JsonNode? entry in testCase!["shelf"]!.AsArray())
                shelf.Add(new ReferenceCourse.Shelved(
                    ReferenceCourse.ShownName(entry!["code"]!.ToString(), Number(entry["copyNumber"])),
                    Number(entry["year"]), "FOLDER" + shelf.Count, entry["madeGroup"]?.ToString()));
            JsonNode placing = testCase["placing"]!;
            string name = testCase["name"]!.ToString();
            names.Add(name);
            ReferenceShelf.Place place = placing["madeGroup"]?.ToString() is { } made
                ? new ReferenceShelf.Place.Made(made) : ReferenceShelf.Place.ForYear(Number(placing["year"]));
            int? given = ReferenceCourse.CopyNumberForAnArrival(placing["code"]!.ToString(), place, shelf);
            if (given != Number(testCase["expect"])) failing.Add(name);
        }
        var deferred = NamedGapLedger.GapsIn(NamedGapLedger.CopyNumberGivenCases, names, names.Except(failing));
        var unexplained = failing.Where(name => !deferred.Contains(name)).ToList();
        Assert.True(unexplained.Count == 0, string.Join("; ", unexplained));
    }

    /// <summary>What the build is handed: the folder, and settings whose code is the real one.</summary>
    [Fact]
    public void AnArrivalWritesTheNumberAndKeepsTheRealCode()
    {
        string folder = WriteACourse("ICS3U-2025-2", """{"course_code":"ICS3U","section_numbers":[1]}""");
        var made = ReferenceCopier.MakeIntoAReferenceCourse(folder, 2025, copyNumber: 2);
        Assert.Equal(new ReferenceCopier.Made("ICS3U-2025-2", "ICS3U 2", 2025, 1), made);
        JObject written = SettingsIn(folder);
        Assert.Equal("ICS3U", (string?)written["course_code"]);
        Assert.Equal(JTokenType.Integer, written["reference_copy_number"]!.Type);
        Assert.Equal(2, (int)written["reference_copy_number"]!);
    }

    /// <summary>A number given among another folder's courses is not kept.</summary>
    [Fact]
    public void AnArrivalWithNoNumberClearsOneItCameWith()
    {
        string folder = WriteACourse("ICS3U-2025", """{"course_code":"ICS3U","section_numbers":[1],"reference_copy_number":3}""");
        var made = ReferenceCopier.MakeIntoAReferenceCourse(folder, 2025);
        Assert.Equal("ICS3U", made.ShownCode);
        Assert.False(SettingsIn(folder).ContainsKey("reference_copy_number"));
    }

    /// <summary>Set School Year… keeps the number, and is refused only where the very same name stands, by that name.</summary>
    [Fact]
    public void ChangingTheYearIsRefusedByTheWholeName()
    {
        var today = new DateOnly(2026, 9, 20);
        var second = Kept("ICS3U-2024-2", "ICS3U", 2, year: 2024);
        var besideTheFirst = ReferenceCourse.Shelf(new[] { second, Kept("ICS3U-2025", "ICS3U") }, today);
        Assert.Null(ReferenceCourse.ShelfTrouble(ReferenceCourse.ShownCode(second), 2025, besideTheFirst, second.Code));
        var besideASecond = ReferenceCourse.Shelf(new[] { second, Kept("ICS3U-2025-2", "ICS3U", 2) }, today);
        Assert.Equal(ReferenceCourse.CodeAlreadyInThatYear("ICS3U 2", "2025\u201326"),
            ReferenceCourse.ShelfTrouble(ReferenceCourse.ShownCode(second), 2025, besideASecond, second.Code));

        second.Configuration.SetReferenceSchoolYear(2025);
        Assert.Equal("ICS3U 2", ReferenceCourse.ShownCode(second));
    }

    // ---- The order, and finding it ---------------------------------------------------

    /// <summary><c>groups.orderCases</c>, every one that names a group's courses in order (<c>expectFolders</c>).</summary>
    [Fact]
    public void AGroupsCoursesAreDrawnInTheContractsOrder()
    {
        int groupsRead = 0;
        foreach (JsonNode? testCase in Rule["groups"]!["orderCases"]!.AsArray())
        {
            if (testCase!["expectFolders"] is not JsonObject expectedByGroup) continue;
            Assert.Null(testCase["file"]);   // a case with made groups is ReferenceShelfTests' to run
            var courses = new List<Course>();
            foreach (JsonNode? entry in testCase["courses"]!.AsArray())
                courses.Add(Kept(entry!["folder"]!.ToString(), entry["code"]!.ToString(), Number(entry["copyNumber"]), Number(entry["year"])));
            foreach (var (title, folders) in expectedByGroup)
            {
                var inThisGroup = courses.Where(course =>
                    SchoolYear.Label((int)course.Configuration.StoredReferenceSchoolYear!) == title);
                Assert.Equal(folders!.AsArray().Select(folder => folder!.ToString()),
                    ReferenceCourse.InOrder(inThisGroup).Select(course => course.Code));
                groupsRead++;
            }
        }
        Assert.True(groupsRead >= 1, "no order case names its folders");
    }

    [Fact]
    public void TwoOfOneNameKeepTheFoldersOrder()
    {
        var courses = new[] { Kept("ICS3U-2025-2", "ICS3U"), Kept("ICS3U-2025", "ICS3U") };
        Assert.Equal(new[] { "ICS3U-2025", "ICS3U-2025-2" }, ReferenceCourse.InOrder(courses).Select(course => course.Code));
    }

    /// <summary>
    /// What this app's own assistant calls a course kept for reference that a
    /// teacher or the model names: by its number, found by its real code, and
    /// never a course being taught.
    /// </summary>
    [Fact]
    public void TheAssistantsWindowNamesASecondCopyWithItsNumber()
    {
        var first = Kept("ICS3U-2025", "ICS3U");
        var second = Kept("ICS3U-2025-2", "ICS3U", 2);
        var live = Kept("ICS3U", "ICS3U", kept: false);

        // Only the second copy is left: the code still finds it.
        Assert.Equal("ICS3U 2", ReferenceCourse.NamedForReference("ics3u", new[] { second }));
        Assert.Equal("ICS3U 2", ReferenceCourse.NamedForReference(" ICS3U-2025-2 ", new[] { first, second }));
        Assert.Equal("ICS3U 2", ReferenceCourse.NamedForReference("ICS3U 2", new[] { first, second }));
        // Whichever the folder is read first, "ICS3U" is the first copy's name.
        Assert.Equal("ICS3U", ReferenceCourse.NamedForReference("ICS3U", new[] { second, first }));
        Assert.Null(ReferenceCourse.NamedForReference("ICS3U", new[] { first, second, live }));
        Assert.Equal("ICS3U 2", ReferenceCourse.NamedForReference("ICS3U 2", new[] { first, second, live }));
        Assert.Null(ReferenceCourse.NamedForReference("ICS4U", new[] { first, second }));
    }

    // ---- The windows, whose code is what can be read here ----------------------------

    private static string Window(string file) =>
        File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", file));

    [Fact]
    public void TheWindowsAskTheseRules()
    {
        Assert.Contains("in ReferenceCourse.InOrder(group))", Window("SidebarPane.Reference.cs"));
        Assert.Contains("ReferenceCourseNamed = named => ReferenceCourse.NamedForReference(named,", Window("AssistWindow.xaml.cs"));
        // A printed page's corner says the real code, never the number.
        Assert.Contains("PrintCorners.Sketch(Config, ReferenceCourse.RealCode(_course))", Window("CourseSettingsView.xaml.cs"));
    }
}
