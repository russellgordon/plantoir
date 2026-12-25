using System.Text.Json.Nodes;
using Plantoir.Core.Catalogs;

namespace Plantoir.Tests;

/// <summary>
/// "Did you mean ICS2O, with the letter O?" in New Course (#1019, ruling 127):
/// <c>course-management.json</c> → <c>courseCode.didYouMean</c>, over the real
/// course lists. The mac's are <c>CourseCodeSlipTests.swift</c>. The dialog
/// cannot be built here, so its wiring is held by its source; that the offer is
/// really drawn and pressed is <c>NewCourseWizardUiTests</c>' to see.
/// </summary>
public class CourseCodeSlipTests
{
    private static JsonNode Rules => ContractLoader.LoadJson("course-management.json")["courseCode"]!["didYouMean"]!;

    private static List<CourseCatalogEntry> Courses(string province)
    {
        string file = province == "BC" ? "british_columbia_secondary_courses.json" : "ontario_secondary_courses.json";
        List<CourseCatalogEntry> courses = CourseCatalog.LoadEntries(
            Path.Combine(ContractLoader.RepositoryRoot, "support", file), province);
        Assert.NotEmpty(courses);
        return courses;
    }

    private static string DialogSource => File.ReadAllText(Path.Combine(
        ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "NewCourseDialog.cs")).Replace("\r\n", "\n");

    /// <summary>One method of the dialog, up to its closing brace.</summary>
    private static string Method(string opening)
    {
        string source = DialogSource;
        int start = source.IndexOf(opening, StringComparison.Ordinal);
        Assert.True(start >= 0, opening + " is gone");
        return source[start..source.IndexOf("\n    }\n", start, StringComparison.Ordinal)];
    }

    // ---- The contract ------------------------------------------------------------------

    [Fact]
    public void EveryCaseOfTheContract()
    {
        JsonArray cases = Rules["cases"]!.AsArray();
        Assert.Equal(20, cases.Count);
        foreach (JsonNode? testCase in cases)
        {
            string typed = testCase!["typed"]!.ToString();
            string province = testCase["province"]!.ToString();
            CourseCodeSlip? slip = CourseCodeSlip.Found(typed, province, Courses(province));
            string what = $"typed “{typed}”, {province}: ";
            Assert.Equal(what + testCase["expectCode"], what + slip?.Code);
            Assert.Equal(what + testCase["expectSentence"], what + slip?.Sentence);
            Assert.Equal(what + testCase["expectButton"], what + slip?.ButtonTitle);
        }
    }

    [Fact]
    public void TheRulesListsAndWordsAreTheContracts()
    {
        var swaps = new List<string>();
        foreach (JsonNode? pair in Rules["swaps"]!.AsArray()) swaps.Add($"{pair![0]}{pair[1]}");
        var ours = new List<string>();
        foreach (var (one, other) in CourseCodeSlip.Swaps) ours.Add($"{one}{other}");
        Assert.Equal(swaps, ours);

        var formerCodes = new List<string>();
        foreach (JsonNode? code in Rules["formerCodes"]!.AsArray()) formerCodes.Add(code!.ToString());
        Assert.Equal(formerCodes, CourseCodeSlip.FormerCodes);

        Assert.Equal(Rules["letterSentence"]!.ToString(), CourseCodeSlip.LetterSentence);
        Assert.Equal(Rules["numberSentence"]!.ToString(), CourseCodeSlip.NumberSentence);
        Assert.Equal(Rules["button"]!.ToString(), CourseCodeSlip.Button);
    }

    /// <summary>The three parts drawn, the middle one in bold, are the sentence.</summary>
    [Fact]
    public void TheCodeStandsBetweenTheSentencesTwoParts()
    {
        var slip = new CourseCodeSlip("ICS2O", 'O');
        Assert.Equal(("Did you mean ", ", with the letter O?"), (slip.BeforeTheCode, slip.AfterTheCode));
        Assert.Equal("Did you mean ICS2O, with the letter O?", slip.Sentence);
    }

    // ---- New Course's wiring, by its source --------------------------------------------

    /// <summary>Asked again when the code changes and when the province does: the offer is of the province chosen.</summary>
    [Fact]
    public void TheOfferFollowsTheCodeAndTheProvince()
    {
        string source = DialogSource;
        foreach (string change in new[] { "_codeBox.TextChanged += ", "_provinceBox.SelectionChanged += " })
        {
            string handler = source[source.IndexOf(change, StringComparison.Ordinal)..];
            Assert.Contains("RefreshCodeOffer();", handler[..handler.IndexOf("};", StringComparison.Ordinal)]);
        }
        Assert.Contains("CourseCodeSlip.Found(_codeBox.Text, _province, CourseNameCatalogs.ForProvince(_province))",
                        Method("private void RefreshCodeOffer()"));
    }

    /// <summary>Directly under the box, above why the code is refused.</summary>
    [Fact]
    public void TheOfferStandsDirectlyUnderTheCodeBox()
    {
        Assert.Contains("_codeEntry.PutUnderTheBox(BuildCodeOffer());", DialogSource);
        string entry = File.ReadAllText(Path.Combine(
            ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "RefusedEntry.cs"));
        Assert.Contains("SetRow(part, 1);", entry);
        Assert.Contains("SetRow(Sentence, 2);", entry);
    }

    /// <summary>The code is changed by the button's press and by nothing else the offer does.</summary>
    [Fact]
    public void OnlyTheButtonPutsTheCodeInTheBox()
    {
        Assert.Contains("_useTheCodeMeant.Click += (_, _) => UseTheCodeMeant();", DialogSource);
        Assert.Contains("_codeBox.Text = slip.Code;", Method("private void UseTheCodeMeant()"));
        Assert.DoesNotContain("_codeBox.Text =", Method("private void RefreshCodeOffer()"));
    }
}
