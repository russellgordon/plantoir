using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Expectation = Plantoir.Core.Models.CurriculumConnectionExample.Expectation;

namespace Plantoir.Tests;

/// <summary>
/// What the two pictures of Course Settings' Curriculum connections show
/// (#1070, rulings 92 and 234.2; <c>shared-rules.json</c> →
/// <c>curriculumRules.connectionForms.courseSettings</c>), from real folders.
/// </summary>
public sealed class CurriculumConnectionExampleTests : IDisposable
{
    // ---- Stored properties -----------------------------------------------------------

    private const string Ontario = "Ontario Curriculum", CollegeBoard = "College Board Curriculum";

    private readonly string _course = RunOwnedTempFolders.Create("plantoir-connection-example-");

    // ---- Computed properties ---------------------------------------------------------

    private static JsonNode Contract => ContractLoader.LoadJson("shared-rules.json")["curriculumRules"]!;

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        try { Directory.Delete(_course, recursive: true); } catch { }
    }

    private void Write(string page, string text)
    {
        string path = Path.Combine(_course, page.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    private IReadOnlyList<Expectation> Shown(params string[] declared) =>
        CurriculumConnectionExample.Shown(_course, declared, ["Concepts", CollegeBoard, Ontario]);

    private static List<string> Codes(IReadOnlyList<Expectation> shown) => shown.Select(expectation => expectation.Code).ToList();

    // ---- Tests -----------------------------------------------------------------------

    /// <summary>A course with none of its own shows the ruled three, word for word.</summary>
    [Fact]
    public void ACourseWithNoExpectationsShowsTheFixedSet()
    {
        var fixedSet = Contract["connectionForms"]!["courseSettings"]!["fixedSet"]!.AsArray()
            .Select(one => new Expectation(one!["code"]!.ToString(), one["text"]!.ToString())).ToList();
        Assert.Equal(3, fixedSet.Count);
        Assert.Equal(fixedSet, Shown(Ontario));
        Write(Ontario + "/About this folder.md", "Words.");
        Assert.Equal(fixedSet, Shown(Ontario));
    }

    /// <summary>Two are both shown, in their own words, with no fixed one beside them.</summary>
    [Fact]
    public void ACourseWithTwoExpectationsShowsBoth()
    {
        Write(Ontario + "/B/B2.1.md", "---\ntitle: B2.1\n---\ndescribe a circuit ^b21\n");
        Write(Ontario + "/A/A1.2.md", "plan an investigation\n");
        Assert.Equal(new[] { new Expectation("A1.2", "plan an investigation"), new Expectation("B2.1", "describe a circuit") }, Shown(Ontario));
    }

    /// <summary>The map's first three of five: by number, not by name, and of two pages with one code the one in the fewest folders.</summary>
    [Fact]
    public void ACourseWithFiveExpectationsShowsTheMapsFirstThree()
    {
        foreach (string code in new[] { "A10.1", "A2.1", "B1.1", "A2.10" }) Write($"{Ontario}/{code}.md", code + " in words");
        Write(Ontario + "/Old/A1.1.md", "the copy");
        Write(Ontario + "/a1.1.md", "the page");
        Write(Ontario + "/.trash/A0.1.md", "thrown away");
        IReadOnlyList<Expectation> shown = Shown(Ontario);
        Assert.Equal(new[] { "a1.1", "A2.1", "A2.10" }, Codes(shown));
        Assert.Equal("the page", shown[0].Text);
    }

    /// <summary>Two maps: the primary one's first, whatever the names' order, then the other's.</summary>
    [Fact]
    public void ThePrimaryMapsExpectationsComeFirst()
    {
        Write(CollegeBoard + "/1.A.md", "a skill");
        Write(CollegeBoard + "/2.A.md", "another");
        Write(Ontario + "/B1.1.md", "of Ontario's");
        Write(Ontario + "/C1.1.md", "of Ontario's");
        Assert.Equal(new[] { "B1.1", "C1.1", "1.A" }, Codes(Shown(Ontario, CollegeBoard)));
        Assert.Equal(new[] { "1.A", "2.A", "B1.1" }, Codes(Shown(CollegeBoard, Ontario)));
    }

    /// <summary>Every <c>curriculumRules.coverageMapOrder</c> case.</summary>
    [Fact]
    public void TheOrderIsTheCoverageMaps()
    {
        int run = 0;
        foreach (JsonNode? one in Contract["coverageMapOrder"]!["cases"]!.AsArray())
        {
            run++;
            Assert.Equal(one!["sorted"]!.AsArray().Select(code => code!.ToString()),
                         CurriculumConnectionExample.InMapOrder(one["codes"]!.AsArray().Select(code => code!.ToString())));
        }
        Assert.True(run >= 1);
    }
}
