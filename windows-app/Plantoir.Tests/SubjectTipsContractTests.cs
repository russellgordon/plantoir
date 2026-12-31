using System.Text.Json.Nodes;
using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// #1194: which subject tip a course gets, and when its place in a window is
/// ready, against <c>contracts/shared-rules.json</c> → <c>tips.subjectTips</c>.
/// Its words, when it comes and what follows it are <c>TipsContractTests</c>',
/// through the model.
/// </summary>
public sealed class SubjectTipsContractTests
{
    private static JsonNode Contract => ContractLoader.LoadJson("shared-rules.json")["tips"]!["subjectTips"]!;

    private const string AtLanguageAndRegion = "showDatesInFrench";

    /// <summary>
    /// The whole course code, and nothing less, gives the tip (235.1). MUST
    /// FAIL with a lookup by the first letters (BAND, CHEM), and with a
    /// school's ending taken for British Columbia.
    /// </summary>
    [Fact]
    public void EachCodeGetsTheTipTheContractSays()
    {
        var cases = Contract["whichCourse"]!["cases"]!.AsArray();
        Assert.NotEmpty(cases);
        foreach (JsonNode? one in cases)
        {
            string code = (string)one!["code"]!;
            string? id = SubjectTips.IdFor(code);
            Assert.True((string?)one["expect"] == id, $"“{code}” gets {id ?? "none"}");
        }
    }

    [Fact]
    public void TheTwoTablesAreTheContracts()
    {
        JsonNode which = Contract["whichCourse"]!;
        IsTheSameTable(which["ontario"]!.AsObject(), SubjectTips.Ontario);
        IsTheSameTable(which["britishColumbia"]!.AsObject(), SubjectTips.BritishColumbia);
    }

    private static void IsTheSameTable(JsonObject expected, IReadOnlyDictionary<string, IReadOnlyList<string>> table)
    {
        Assert.NotEmpty(expected);
        Assert.Equal(expected.Select(row => row.Key).Order(StringComparer.Ordinal), table.Keys.Order(StringComparer.Ordinal));
        foreach (var row in expected)
            Assert.Equal(row.Value!.AsArray().Select(code => (string)code!), table[row.Key]);
    }

    /// <summary>
    /// MUST FAIL with a club or a course kept for reference given a tip, and
    /// with a French course in French already given one.
    /// </summary>
    [Fact]
    public void EachPlaceIsReadyAsTheContractSays()
    {
        JsonObject defaults = Contract["place"]!["defaults"]!.AsObject();
        var cases = Contract["place"]!["cases"]!.AsArray();
        Assert.NotEmpty(cases);
        foreach (JsonNode? one in cases)
        {
            string name = (string)one!["name"]!;
            JsonObject given = one["given"]!.AsObject();
            foreach (var fact in given)
                Assert.True(fact.Key == "course_code" || defaults.ContainsKey(fact.Key), $"{name}: {fact.Key} is no fact");
            JsonNode Fact(string key) => (given[key] ?? defaults[key])!;

            var place = new SubjectTipPlace(
                CourseCode: (string)Fact("course_code")!,
                Scheme: ClassPageSchemes.Reading((string)Fact("class_page_scheme")!),
                KeptForReference: (bool)Fact("kept_for_reference"),
                Locale: (string)Fact("locale")!,
                Selected: Selected((string)Fact("selected")!),
                ObsidianIsInstalled: (bool)Fact("obsidianIsInstalled"));
            string? id = SubjectTips.PlaceReady(place);
            Assert.True((string?)one["expect"] == id, $"{name}: {id ?? "none"}");
        }
    }

    private static SubjectTipSelection Selected(string said) => said switch
    {
        "section" => SubjectTipSelection.Section,
        "courseSettings" => SubjectTipSelection.CourseSettings,
        "coursePlanning" => SubjectTipSelection.CoursePlanning,
        _ => throw new ArgumentOutOfRangeException(nameof(said), said, "is nothing this test knows"),
    };

    /// <summary>
    /// The control stays a tip's place while the tip may not come: Obsidian not
    /// installed, or French chosen. MUST FAIL with the place gone once French is chosen.
    /// </summary>
    [Fact]
    public void TheControlOfATipStaysItsPlace()
    {
        var french = new SubjectTipPlace("FSF1D", ClassPageScheme.UnitDay, false, "fr-FR", SubjectTipSelection.CourseSettings, true);
        Assert.Null(SubjectTips.PlaceReady(french));
        Assert.Equal(AtLanguageAndRegion, SubjectTips.WithItsControlHere(french));
        Assert.Null(SubjectTips.WithItsControlHere(french with { Selected = SubjectTipSelection.CoursePlanning }));
        var mathematics = new SubjectTipPlace("MPM2D", ClassPageScheme.UnitDay, false, "en-US", SubjectTipSelection.Section, false);
        Assert.Null(SubjectTips.PlaceReady(mathematics));
        Assert.Equal("addAGeoGebraSketch", SubjectTips.WithItsControlHere(mathematics));
        Assert.Null(SubjectTips.WithItsControlHere(mathematics with { KeptForReference = true }));
    }

    /// <summary>
    /// The loop of <c>place.rule</c>: a tip that waits for its feature has no
    /// place ready, and has its own once it waits no longer, so the piece that
    /// finishes a feature changes nothing here. MUST FAIL with a waiting tip's
    /// place ready.
    /// </summary>
    [Fact]
    public void ATipThatWaitsForItsFeatureHasNoPlaceReady()
    {
        var which = Contract["whichCourse"]!["cases"]!.AsArray();
        List<Tip> allWaiting = SubjectTips.All.Select(tip => tip with { WaitsFor = "#1194" }).ToList();
        List<Tip> noneWaiting = SubjectTips.All.Select(tip => tip with { WaitsFor = null }).ToList();
        Assert.NotEmpty(SubjectTips.All);
        foreach (Tip tip in SubjectTips.All)
        {
            string code = (string)which.First(one => (string?)one!["expect"] == tip.Id)!["code"]!;
            var place = new SubjectTipPlace(
                CourseCode: code,
                Scheme: ClassPageScheme.UnitDay,
                KeptForReference: false,
                Locale: "en-US",
                Selected: tip.Id == AtLanguageAndRegion ? SubjectTipSelection.CourseSettings : SubjectTipSelection.Section,
                ObsidianIsInstalled: true);
            Assert.Null(SubjectTips.PlaceReady(place, allWaiting));
            Assert.Equal(tip.Id, SubjectTips.PlaceReady(place, noneWaiting));
            Assert.Equal(tip.WaitsFor is null ? tip.Id : null, SubjectTips.PlaceReady(place));
        }
    }
}
