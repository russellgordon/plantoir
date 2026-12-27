using System.Text;
using System.Text.Json.Nodes;
using Plantoir.Core.Catalogs;
using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// #986: what each section's small preview shows, against every case of the
/// contract (<c>shared-rules.json</c> → <c>sectionPreviewLook</c>), its sample
/// words, and which section Course Settings shows the settings of.
/// </summary>
public class SectionPreviewLookTests
{
    private static JsonNode Rules => ContractLoader.LoadJson("shared-rules.json");

    private static IReadOnlyList<ColourScheme> Schemes =>
        ColourSchemeCatalog.Load(ContractLoader.RepositoryRoot);

    private static SectionPreviewLook Look(string config, int section) =>
        SectionPreviewLook.For(CourseConfiguration.FromBytes(Encoding.UTF8.GetBytes(config)), section, Schemes);

    [Fact]
    public void EveryCaseOfTheContractHolds()
    {
        var cases = Rules["sectionPreviewLook"]!["cases"]!.AsArray();
        Assert.Equal(10, cases.Count);
        foreach (var one in cases)
        {
            var expect = one!["expect"]!;
            string Said(string key) => expect[key]!.ToString();
            var wanted = new SectionPreviewLook(Said("siteTitle"), Said("pageTitle"), Said("background"), Said("text"),
                                                Said("link"), Said("headerFont"), Said("bodyFont"), "Unit");
            var look = Look(one["config"]!.ToJsonString(), (int)one["section"]!);
            Assert.True(wanted == look, $"{one["name"]}: expected {wanted}, was {look}");
        }
    }

    /// <summary>
    /// #1195: every look a teacher can choose shows the link colour its website
    /// wears (<c>scheme-colours.json</c>): as the app loads it, light and dark,
    /// and, for a light one, in the section's picture and the swatches.
    /// </summary>
    [Fact]
    public void EveryLookShowsTheLinkColourItsWebsiteWears()
    {
        var looks = ContractLoader.LoadJson("scheme-colours.json")["looks"]!.AsArray();
        Assert.Equal(86, looks.Count);
        int lightLooksThatDiffer = 0;
        foreach (var one in looks)
        {
            string id = one!["scheme"]!.ToString(), look = one["look"]!.ToString(), link = one["link"]!.ToString();
            var scheme = Schemes.Single(s => s.Id == id);
            if (look == "darkMode")
            {
                Assert.True(link == scheme.DarkModeColors["secondary"], $"{id}, dark: {scheme.DarkModeColors["secondary"]}, not {link}");
                continue;
            }
            Assert.Equal("lightMode", look);
            string picture = Look($$$"""{"course_code": "ICS3U", "section_numbers": [1], "color_schemes": {"section1": "{{{id}}}"}}""", 1).Link;
            foreach (var (where, shown) in new[]
                     {
                         ("loaded", scheme.LightModeColors["secondary"]), ("the first swatch", scheme.SwatchValues[0]), ("the picture", picture),
                     })
                Assert.True(link == shown, $"{id}, {where}: {shown}, not {link}");
            if (link != one["written"]!.ToString()) lightLooksThatDiffer++;
        }
        Assert.Equal(11, lightLooksThatDiffer);
    }

    /// <summary>Only the link colour is not the scheme's own, and an unlisted scheme has the colours of the one it is the same as.</summary>
    [Fact]
    public void EveryOtherColourIsTheSchemesOwn()
    {
        var own = ColourSchemeCatalog.Parse(File.ReadAllBytes(ContractLoader.GetSupportPath("colour_schemes.json")));
        var loaded = Schemes;
        Assert.Equal(own.Select(s => s.Id), loaded.Select(s => s.Id));
        static IEnumerable<(string, string)> But(IReadOnlyDictionary<string, string> colours) =>
            colours.Where(c => c.Key != "secondary").Select(c => (c.Key, c.Value));
        static IEnumerable<(string, string)> All(IReadOnlyDictionary<string, string> colours) =>
            colours.Select(c => (c.Key, c.Value));
        foreach (var (written, shown) in own.Zip(loaded))
        {
            Assert.Equal(But(written.LightModeColors), But(shown.LightModeColors));
            Assert.Equal(But(written.DarkModeColors), But(shown.DarkModeColors));
            if (shown.SameAs is null) continue;
            var named = loaded.Single(s => s.Id == shown.SameAs);
            Assert.Equal(All(named.LightModeColors), All(shown.LightModeColors));
            Assert.Equal(All(named.DarkModeColors), All(shown.DarkModeColors));
        }
    }

    /// <summary>Both places that show a scheme load it from the app's own recipe folder, which holds both files.</summary>
    [Fact]
    public void BothViewsLoadTheSchemesFromTheRecipeFolder()
    {
        foreach (string view in new[] { "CourseSettingsView.xaml.cs", "NewCourseDialog.cs" })
            Assert.Contains("ColourSchemeCatalog.Load(BundledToolchain.Root)",
                File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", view)));
    }

    /// <summary>An id no list knows is built in the standard colours; a graded course's short label is not shown (<c>resolve_header_label</c>).</summary>
    [Fact]
    public void AnUnknownSchemeIsTheStandardOneAndAGradedCodeKeepsItsCode()
    {
        var look = Look("""{"course_code": "ics3u", "course_name": "N", "custom_short_name": "CS", "section_numbers": [1], "color_schemes": {"section1": "no-such-scheme"}}""", 1);
        Assert.Equal("📚 ICS3U S1", look.SiteTitle);
        Assert.Equal(("#faf8f8", "#2b2b2b", "#284b63"), (look.Background, look.Text, look.Link));
    }

    [Fact]
    public void TheSampleWordsAreTheContracts()
    {
        var wording = Rules["courseSettingsWording"]!;
        foreach (var (key, said) in new[]
                 {
                     ("sectionSettingsHeader", CourseSettingsWording.SectionSettingsHeader),
                     ("settingsForLabel", CourseSettingsWording.SettingsForLabel),
                     ("sectionPreviewWelcome", CourseSettingsWording.SectionPreviewWelcome),
                     ("sectionPreviewWelcomeLink", CourseSettingsWording.SectionPreviewWelcomeLink),
                     ("sectionPreviewStart", CourseSettingsWording.SectionPreviewStart("{unitWord}")),
                     ("sectionPreviewStartLink", CourseSettingsWording.SectionPreviewStartLink("{unitWord}")),
                     ("sectionPreviewSearch", CourseSettingsWording.SectionPreviewSearch),
                 })
            Assert.Equal(wording[key]!.ToString(), said);
        Assert.Equal(wording["sectionPreviewSidebar"]!.AsArray().Select(n => n!.ToString()), CourseSettingsWording.SectionPreviewSidebar);
        Assert.Contains(CourseSettingsWording.SectionPreviewWelcomeLink, CourseSettingsWording.SectionPreviewWelcome);
    }

    /// <summary>The page's second line uses the course's own word for a unit (Round 43 ruling 76), and is what the likeness draws.</summary>
    [Fact]
    public void TheStartLineUsesTheCoursesOwnUnitWord()
    {
        var cases = Rules["sectionPreviewLook"]!["startLineCases"]!.AsArray();
        Assert.Equal(2, cases.Count);
        foreach (var one in cases)
        {
            string word = Look(one!["config"]!.ToJsonString(), 1).UnitWord;
            Assert.Equal(one["line"]!.ToString(), CourseSettingsWording.SectionPreviewStart(word));
            Assert.Equal(one["link"]!.ToString(), CourseSettingsWording.SectionPreviewStartLink(word));
            Assert.Contains(one["link"]!.ToString(), one["line"]!.ToString());
        }
        string row = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "SectionPreviewRow.cs"));
        Assert.Contains("Line(CourseSettingsWording.SectionPreviewStart(look.UnitWord), CourseSettingsWording.SectionPreviewStartLink(look.UnitWord))", row);
    }

    [Fact]
    public void TheChoiceIsAlwaysASectionTheCourseHas()
    {
        var chosen = new ChosenSection();
        Assert.Equal(2, chosen.Among(new[] { 2, 3, 5 }));   // opens on the first
        chosen.Choose(3);
        Assert.Equal(3, chosen.Among(new[] { 2, 3, 5 }));
        Assert.Equal(3, chosen.Among(new[] { 1, 2, 3, 5 }));   // one added: it does not move
        Assert.Equal(2, chosen.Among(new[] { 2, 5 }));   // the chosen one removed: the first left
        Assert.Null(chosen.Among(Array.Empty<int>()));
    }

    /// <summary>Once settled on the first left, a removed section that comes back does not take the choice back.</summary>
    [Fact]
    public void ASectionPutBackDoesNotTakeTheChoiceBack()
    {
        var chosen = new ChosenSection();
        chosen.Choose(3);
        Assert.Equal(1, chosen.Among(new[] { 1, 2 }));
        Assert.Equal(1, chosen.Among(new[] { 1, 2, 3 }));
    }
}
