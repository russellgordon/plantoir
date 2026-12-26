using System.Text;
using System.Text.Json.Nodes;
using Newtonsoft.Json.Linq;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// The form a course's Curriculum connections take, and the shipped text
/// Plantoir writes in that form (#1070; the mac's
/// <c>CurriculumConnectionFormTests</c>). The cases are
/// <c>shared-rules.json</c> → <c>curriculumRules.connectionForms</c>, which
/// setup runs too. A folder added in Course Settings, in memory, is
/// <c>foldersAddedLater.foldedCases</c> (<see cref="FolderScaffoldContractTests"/>).
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class CurriculumConnectionFormTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-connection-form-");

    // ---- Computed properties -------------------------------------------------------

    private static JsonNode Forms => ContractLoader.LoadJson("shared-rules.json")["curriculumRules"]!["connectionForms"]!;

    // ---- Functions -----------------------------------------------------------------

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    /// <summary>The value the setting's key holds for a form.</summary>
    private static string Spelled(CurriculumConnectionForm form) => form switch
    {
        CurriculumConnectionForm.Listed => "listed",
        CurriculumConnectionForm.Folded => "folded",
        _ => throw new ArgumentOutOfRangeException(nameof(form)),
    };

    /// <summary>The form a course's settings give with <paramref name="stored"/> under the key, or with no key when it is null.</summary>
    private static string FormOf(JToken? stored)
    {
        var values = new JObject { ["course_code"] = "ICS3U" };
        if (stored is not null) values["curriculum_connections"] = stored;
        return Spelled(CourseConfiguration.FromDictionary(values).CurriculumConnections);
    }

    private static string Folded(string text) => CurriculumConnectionForm.Folded.AppliedToAShippedPage(text);

    private static string Listed(string text) => CurriculumConnectionForm.Listed.AppliedToAShippedPage(text);

    /// <summary>
    /// The page with its connection folded and its markers gone, as a page
    /// Plantoir has written. A page with no markers is given them first: only
    /// a shipped page is ever folded this way, and it always has them.
    /// </summary>
    private static string FoldedAndWritten(string page)
    {
        string marked = page.Contains(FolderScaffold.CurriculumBlockStart, StringComparison.Ordinal)
            ? page
            : FolderScaffold.CurriculumBlockStart + "\n" + page + FolderScaffold.CurriculumBlockEnd + "\n";
        return FolderScaffold.RemovingCurriculumMarkers(Folded(marked), keepingContent: true);
    }

    // ---- The setting -----------------------------------------------------------------

    [Fact]
    public void TheSettingIsReadAsTheContractSays()
    {
        JsonNode setting = Forms["setting"]!;
        Assert.Equal("curriculum_connections", setting["key"]!.ToString());

        var known = new List<string>();
        foreach (CurriculumConnectionForm form in Enum.GetValues<CurriculumConnectionForm>()) known.Add(Spelled(form));
        var values = new List<string>();
        foreach (JsonNode? value in setting["values"]!.AsArray()) values.Add(value!.ToString());
        Assert.Equal(values, known);
        foreach (string value in values) Assert.Equal(value, FormOf(value));

        string absentMeans = setting["absentMeans"]!.ToString();
        Assert.Equal(absentMeans, FormOf(null));
        Assert.Equal(absentMeans, FormOf("a word from a newer Plantoir"));
        Assert.Equal(absentMeans, FormOf(true));
        Assert.Equal(absentMeans, FormOf(JValue.CreateNull()));
    }

    // ---- The two texts ---------------------------------------------------------------

    /// <summary>
    /// Every page of <c>mapCases</c>, and the two texts of the rule: the page
    /// written listed in full is the contract's listed text, and the same page
    /// folded is the contract's box, to the byte.
    /// </summary>
    [Fact]
    public void EveryMapCaseIsWrittenInBothForms()
    {
        var cases = Forms["mapCases"]!.AsArray();
        Assert.True(cases.Count >= 6, $"mapCases has shrunk to {cases.Count} cases");
        var pages = new List<(string Name, string Listed, string Folded)>
        {
            ("the two texts of the rule", Forms["listedInFull"]!.ToString(), Forms["foldedIntoABox"]!.ToString()),
        };
        foreach (JsonNode? one in cases)
            pages.Add((one!["name"]!.ToString(), one["listedInFull"]!.ToString(), one["foldedIntoABox"]!.ToString()));
        foreach (var (name, listed, folded) in pages)
        {
            Assert.True(listed == Listed(listed), name);
            string expected = FolderScaffold.RemovingCurriculumMarkers(folded, keepingContent: true);
            string written = FoldedAndWritten(listed);
            Assert.True(expected == written, $"{name}\nexpected:\n{expected}\nwritten:\n{written}");
        }
    }

    // ---- A shipped page --------------------------------------------------------------

    /// <summary>
    /// Every <c>turnCases</c> row, which setup's
    /// <c>fold_curriculum_connections</c> runs too; folding twice gives the
    /// same page as folding once.
    /// </summary>
    [Fact]
    public void EveryTurnCase()
    {
        var cases = Forms["turnCases"]!.AsArray();
        Assert.True(cases.Count >= 7, $"turnCases has shrunk to {cases.Count} cases");
        foreach (JsonNode? one in cases)
        {
            string name = one!["name"]!.ToString(), text = one["text"]!.ToString(), expected = one["folded"]!.ToString();
            string folded = Folded(text);
            Assert.True(expected == folded, $"{name}\nexpected:\n{expected}\nwritten:\n{folded}");
            Assert.True(expected == Folded(folded), name + ", folded twice");
            Assert.True(text == Listed(text), name + ", listed");
        }
    }

    /// <summary>
    /// Every <c>installCases</c> row, which setup's
    /// <c>strip_curriculum_blocks</c> runs too: an empty line takes a marker's
    /// place where the marker was all that kept a box apart from the words
    /// beside it.
    /// </summary>
    [Fact]
    public void EveryInstallCase()
    {
        var cases = Forms["installCases"]!.AsArray();
        Assert.True(cases.Count >= 5, $"installCases has shrunk to {cases.Count} cases");
        foreach (JsonNode? one in cases)
        {
            string name = one!["name"]!.ToString(), text = one["text"]!.ToString();
            string with = FolderScaffold.RemovingCurriculumMarkers(text, keepingContent: true);
            string without = FolderScaffold.RemovingCurriculumMarkers(text, keepingContent: false);
            Assert.True(one["withCurriculum"]!.ToString() == with, $"{name}, with the curriculum:\n{with}");
            Assert.True(one["withoutCurriculum"]!.ToString() == without, $"{name}, without it:\n{without}");
        }
    }

    // ---- A folder added in Course Settings, on disk ------------------------------------

    /// <summary>
    /// The page to duplicate is in the form the course's settings name, in a
    /// shared folder and in a per-section one, made by the write Course
    /// Settings makes when a folder is added (#986), so every page made from
    /// it matches the rest of the course.
    /// </summary>
    [Theory]
    [InlineData(null, false)]
    [InlineData("listed", false)]
    [InlineData("folded", true)]
    public async Task ThePageToDuplicateIsInTheCoursesForm(string? stored, bool isABox)
    {
        const string heading = "\n## Curriculum connection\n", box = "\n> [!INFO]- Curriculum connection\n>\n";
        string folder = Path.Combine(_root, "wf"), courseFolder = Path.Combine(folder, "courses", "ICS3U");
        foreach (string made in new[] { "section1", "section2", "Curriculum" }) Directory.CreateDirectory(Path.Combine(courseFolder, made));
        File.WriteAllText(Path.Combine(folder, Workspace.MarkerLauncher), "");
        File.WriteAllText(Path.Combine(courseFolder, "Curriculum", "A1.1.md"), "---\ntitle: A1.1\n---\n");
        var settings = new JObject
        {
            ["course_code"] = "ICS3U",
            ["curriculum_folders"] = new JArray("Curriculum"),
            ["per_section_folders"] = new JArray("All Classes"),
            ["section_numbers"] = new JArray(1, 2),
            ["shared_folders"] = new JArray("Curriculum"),
        };
        if (stored is not null) settings["curriculum_connections"] = stored;
        string settingsFile = Path.Combine(courseFolder, "course_config.json");
        File.WriteAllText(settingsFile, settings.ToString().ReplaceLineEndings("\n"));
        var course = new Course("ICS3U", courseFolder, CourseConfiguration.Load(settingsFile));
        CourseConfiguration asOpened = course.Configuration.ACopy();
        string? template = FolderScaffold.ReadTemplate(
            Path.Combine(ContractLoader.RepositoryRoot, "support", Path.Combine(FolderScaffold.TemplatePathInSupport)));
        Assert.NotNull(template);

        SettingsAutosave.Change? added = null;
        var page = new SettingsAutosave(() => course.Configuration.Values, () => course.Configuration.LastReadOrWritten(),
            change => { added = change; return Task.FromResult(new SettingsAutosave.Attempt(SettingsAutosave.Outcome.Done)); }, _ => { });
        course.Configuration.SharedFolders = course.Configuration.SharedFolders.Append("Labs").ToList();
        course.Configuration.PerSectionFolders = course.Configuration.PerSectionFolders.Append("Exit Tickets").ToList();
        foreach (var (name, scope) in new[] { ("Labs", FolderScope.Shared), ("Exit Tickets", FolderScope.PerSection) })
            page.AlsoMakes(new SettingsAutosave.FolderToMake(name, scope, template,
                () => FolderScaffold.CurriculumPageNames(asOpened, courseFolder), "2026-10-17T09:30:00.000-0400"));
        page.ValuesChanged();
        var list = new UndoForThisProcess(Path.Combine(_root, "state", "undo"), null);
        await CourseConfiguration.WriteOneChangeAsync(course, added!, list, new UndoDoor(list.Journal, list.Maintainers, trail: list.Trail));

        foreach (string place in new[] { "Labs", "section1/Exit Tickets", "section2/Exit Tickets" })
        {
            string text = Encoding.UTF8.GetString(File.ReadAllBytes(
                Path.Combine(courseFolder, place.Replace('/', Path.DirectorySeparatorChar), FolderScaffold.TemplateFileName)));
            Assert.Contains(isABox ? box : heading, text);
            Assert.DoesNotContain(isABox ? heading : box, text);
            Assert.Contains("![[A1.1]]", text);
            Assert.DoesNotContain("%%curriculum-", text);
        }
    }

    // ---- A teacher's own page --------------------------------------------------------

    private static string Page(CurriculumConnectionForm form, string text) => form.AppliedToATeachersPage(text);

    /// <summary>
    /// Every <c>rewrite.cases</c> row, listed to folded and folded to listed,
    /// and each twice over: a page already in the form stays as it is.
    /// </summary>
    [Fact]
    public void EveryRewriteCaseBothWaysAndTwiceOver()
    {
        var cases = Forms["rewrite"]!["cases"]!.AsArray();
        Assert.True(cases.Count >= 58, $"rewrite.cases has shrunk to {cases.Count} cases");
        foreach (JsonNode? one in cases)
            AssertBothWays(one!["name"]!.ToString(), one["listed"]!.ToString(), one["folded"]!.ToString());
    }

    /// <summary>
    /// What names a connection is the handout's own test of the words: every
    /// row of <c>printablePages.curriculumConnection</c>, headings and titles
    /// of boxes, and each of <c>headingWords</c> as it is and with an s.
    /// </summary>
    [Fact]
    public void TheWordsThatNameAConnectionAreTheHandouts()
    {
        JsonNode words = ContractLoader.LoadJson("shared-rules.json")["printablePages"]!["curriculumConnection"]!;
        foreach (JsonNode? word in words["headingWords"]!.AsArray())
        {
            Assert.True(CurriculumConnectionForms.NamesAConnection(word!.ToString()), word.ToString());
            Assert.True(CurriculumConnectionForms.NamesAConnection(word + "s"), word + "s");
        }
        int run = 0;
        foreach (var (list, key) in new[] { ("headings", "heading"), ("callouts", "title") })
        {
            foreach (JsonNode? one in words[list]!.AsArray())
            {
                string text = one![key]!.ToString();
                Assert.True(one["curriculum"]!.GetValue<bool>() == CurriculumConnectionForms.NamesAConnection(text), text);
                run++;
            }
        }
        Assert.True(run >= 13, $"only {run} rows were run");
    }

    /// <summary>Every page of <c>mapCases</c> as a teacher's own, but the one shown as code, which is an example and is left alone.</summary>
    [Fact]
    public void EveryMapCaseIsRewrittenBothWays()
    {
        int shownAsCode = 0;
        foreach (JsonNode? one in Forms["mapCases"]!.AsArray())
        {
            string name = one!["name"]!.ToString(), listed = one["listedInFull"]!.ToString(), folded = one["foldedIntoABox"]!.ToString();
            if (!listed.StartsWith("```", StringComparison.Ordinal))
            {
                AssertBothWays(name, listed, folded);
                continue;
            }
            shownAsCode++;
            Assert.True(listed == Page(CurriculumConnectionForm.Folded, listed), name);
            Assert.True(folded == Page(CurriculumConnectionForm.Listed, folded), name);
        }
        Assert.Equal(1, shownAsCode);
    }

    private static void AssertBothWays(string name, string listed, string folded)
    {
        AssertRewritten(name + ", folded", folded, Page(CurriculumConnectionForm.Folded, listed));
        AssertRewritten(name + ", folded twice", folded, Page(CurriculumConnectionForm.Folded, folded));
        AssertRewritten(name + ", listed", listed, Page(CurriculumConnectionForm.Listed, folded));
        AssertRewritten(name + ", listed twice", listed, Page(CurriculumConnectionForm.Listed, listed));
    }

    private static void AssertRewritten(string name, string expected, string written) =>
        Assert.True(expected == written, $"{name}\nexpected:\n{expected}\nwritten:\n{written}");

    /// <summary>Every <c>rewrite.oneWayCases</c> row, and the same again over what it gave.</summary>
    [Fact]
    public void EveryOneWayCase()
    {
        var cases = Forms["rewrite"]!["oneWayCases"]!.AsArray();
        Assert.True(cases.Count >= 15, $"rewrite.oneWayCases has shrunk to {cases.Count} cases");
        foreach (JsonNode? one in cases)
        {
            string name = one!["name"]!.ToString(), after = one["after"]!.ToString();
            CurriculumConnectionForm chosen = CurriculumConnectionForms.Named(one["chosen"]!.ToString());
            AssertRewritten(name, after, Page(chosen, one["text"]!.ToString()));
            AssertRewritten(name + ", twice", after, Page(chosen, after));
        }
    }

    /// <summary>
    /// Where the end is marked and where it is not (<c>rewrite.theMark</c>),
    /// as the rule written out in Python gives each: code is something the
    /// website shows; so are words straight under the box, which stay outside
    /// it when the page is folded again, with a line of one space above them; an
    /// end marker with nothing under it is the teacher's own; and one that is there already ends his words too.
    /// </summary>
    [Fact]
    public void TheEndIsMarkedOnlyWhereTheRuleSays()
    {
        const string box = "> [!INFO]- Curriculum connection\n>\n> ![[A1.1]]\n", heading = "## Curriculum connection\n\n![[A1.1]]\n";
        const string end = FolderScaffold.CurriculumBlockEnd + "\n", code = "\n```\nprint(1)\n```\n";
        AssertBothWays("code under a box", heading + end + code, box + code);
        AssertRewritten("words straight under a box", heading + end + "Words.\n", Page(CurriculumConnectionForm.Listed, box + "Words.\n"));
        AssertBothWays("words straight under the mark", heading + end + "Words.\n", box + " \nWords.\n");
        AssertRewritten("an end marker with nothing under it", box + end, Page(CurriculumConnectionForm.Folded, heading + end));
        AssertRewritten("words with an end marker under them", heading + "\nWords.\n" + end,
            Page(CurriculumConnectionForm.Listed, box + "\nWords.\n" + end));
    }
}
