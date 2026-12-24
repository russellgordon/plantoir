using System.Text.Json.Nodes;
using Plantoir.Core.Catalogs;
using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// <c>shared-rules.json</c> → <c>colourSchemePicker</c> (#891, #920), against
/// the rows both pickers show. Grove Colours is kept under two ids: the listed
/// one, and the id courses stored before 2.0.0, which is read from the shipped
/// scheme list and never typed here.
/// </summary>
public class ColourSchemePickerTests
{
    // ---- Stored properties ----------------------------------------------

    private const string Grove = "grove-colours";

    private static IReadOnlyList<ColourScheme> Schemes =>
        ColourSchemeCatalog.Load(ContractLoader.GetSupportPath("colour_schemes.json"));

    // ---- Functions --------------------------------------------------------

    private static ColourScheme TwinOf(string listedId) =>
        Schemes.Single(scheme => !scheme.IsListed && scheme.SameAs == listedId);

    [Fact]
    public void EveryCaseShowsTheRowsTheContractSays()
    {
        var cases = ContractLoader.LoadJson("shared-rules.json")["colourSchemePicker"]!["cases"]!.AsArray();
        Assert.True(cases.Count >= 5, $"colourSchemePicker.cases lost cases: {cases.Count}");
        foreach (JsonNode? theCase in cases)
        {
            string name = theCase!["name"]!.ToString();
            string? twinOf = theCase["sectionSchemeIsTheUnlistedTwinOf"]?.ToString();
            string stored = twinOf is null ? theCase["sectionScheme"]!.ToString() : TwinOf(twinOf).Id;
            string selected = twinOf is null ? theCase["selected"]!.ToString() : stored;
            string? placeTaken = theCase["twinTakesThePlaceOf"]?.ToString();

            var expected = Schemes.Where(scheme => scheme.IsListed)
                .Select(scheme => scheme.Id == placeTaken ? stored : scheme.Id).ToList();
            Assert.True(expected.SequenceEqual(ColourSchemeCatalog.SchemesToList(stored, Schemes).Select(scheme => scheme.Id)),
                $"{name}: the schemes offered");

            var rows = ColourSchemeCatalog.RowsFor(stored, Schemes);
            // The row that says none is chosen comes before the schemes, and only then.
            Assert.True((stored.Length == 0 ? expected.Prepend("") : expected).SequenceEqual(rows.Ids), $"{name}: the rows");
            Assert.True(rows.Names.Distinct().Count() == rows.Names.Count, $"{name}: a name is shown twice");
            // An id in no entry chooses no row: the first would name colours the course does not have.
            Assert.True(rows.SelectedIndex == rows.Ids.ToList().IndexOf(selected), $"{name}: row {rows.SelectedIndex} is chosen");
        }
        Assert.Equal(-1, ColourSchemeCatalog.RowsFor("a-scheme-that-is-not-in-the-file", Schemes).SelectedIndex);
        Assert.Equal(CourseSettingsWording.ColourSchemeNoneChosen, ColourSchemeCatalog.RowsFor("", Schemes).Names[0]);
    }

    [Fact]
    public void ANewCourseIsNeverOfferedTheOlderId()
    {
        string older = TwinOf(Grove).Id;
        foreach (string stored in new[] { "", WizardDefaults.DefaultColourSchemeId, Grove })
            Assert.DoesNotContain(older, ColourSchemeCatalog.RowsFor(stored, Schemes).Ids);
    }

    /// <summary>The views draw these rows, and the settings box writes nothing while no row is chosen.</summary>
    [Fact]
    public void BothPickersShowTheseRows()
    {
        string View(string file) => File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", file));
        string settings = View("CourseSettingsView.xaml.cs");
        Assert.Contains("ColourSchemeCatalog.RowsFor(currentScheme, Schemes.Value)", settings, StringComparison.Ordinal);
        Assert.Contains("schemeBox.SelectedIndex = schemeRows.SelectedIndex;", settings, StringComparison.Ordinal);
        Assert.Contains("if (schemeBox.SelectedIndex < 0) return;", settings, StringComparison.Ordinal);
        Assert.Contains("ColourSchemeCatalog.SchemesToList(_schemeId,", View("NewCourseDialog.cs"), StringComparison.Ordinal);
    }
}
