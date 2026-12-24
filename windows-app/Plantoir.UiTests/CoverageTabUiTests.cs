using System.Text;
using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;
using Plantoir.Core.Models;

namespace Plantoir.UiTests;

/// <summary>
/// A section's Coverage tab (#811, the mac's #793) through the real window, on a
/// map SEEDED where a build would have written it: the bar, the lines and the
/// map in the guarded view, that the website is out of the keyboard's reach
/// under it, a click on a code, and the empty tab. The rules are
/// <c>CoverageTabTests</c> and <c>SectionCoverageTests</c> in Plantoir.Tests.
/// </summary>
[Collection("drives the real app")]
public class CoverageTabUiTests
{
    private const string Code = "MPM2D", BuildId = "20261112T190405Z-ab12cd34";
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);
    private static readonly UTF8Encoding Utf8 = new(false);

    /// <summary>Section 1 of a course whose Curriculum folder holds one expectation.</summary>
    private static void WithACurriculum(string courses)
    {
        string course = EndToEnd.WriteCourse(courses, Code, "Maths", new[] { "Concepts", "Curriculum" });
        Directory.CreateDirectory(Path.Combine(course, "Curriculum"));
        File.WriteAllText(Path.Combine(course, "Curriculum", "A1.1.md"), "---\ntitle: A1.1\n---\nAn expectation.\n", Utf8);
    }

    /// <summary>An old map whose whole page is one link, to a code whose page has gone since.</summary>
    private static void SeedAMap(string workspace)
    {
        string section = BuildOutputLocation.ForSection(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Plantoir", "builds",
                         FolderContainers.FolderIdentifier(workspace)), Code, 1);
        string folder = Path.Combine(section, CoverageTab.FolderName);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(section, CoverageTab.BuildIdName), BuildId, Utf8);
        string page = $"map-{BuildId}.html";
        File.WriteAllText(Path.Combine(folder, page),
            "<!doctype html><title>Map</title><a style=\"position:fixed;top:0;left:0;right:0;bottom:0\" "
            + $"href=\"plantoir-coverage:open/{BuildId}/0/A9.9\">A9.9</a>", Utf8);
        File.WriteAllText(Path.Combine(folder, CoverageTab.RecordName), new JsonObject
        {
            ["version"] = 1, ["buildId"] = BuildId, ["page"] = page, ["startedNs"] = 1763000000000000000,
            ["maps"] = new JsonArray(new JsonObject
            {
                ["title"] = "Curriculum Coverage", ["folder"] = "Curriculum", ["expectations"] = 2, ["notYetAddressed"] = 1,
                ["pages"] = new JsonObject { ["A9.9"] = "Curriculum/A9.9.md" },
            }),
        }.ToJsonString(), Utf8);
    }

    private static bool Showing(DrivenApp app, string id)
    {
        try { return app.FindOrNull(id, TimeSpan.FromMilliseconds(200)) is { } found && !found.IsOffscreen; }
        catch { return false; }
    }

    private static void WaitToShow(DrivenApp app, string id) =>
        Assert.True(Retry.WhileFalse(() => Showing(app, id), Patience).Result, $"{id} never showed");

    private static string TrailOf(DrivenApp app)
    {
        string path = Path.Combine(app.StateDirectory, "Logs", "activity.txt");
        return File.Exists(path) ? File.ReadAllText(path) : "";
    }

    private static List<string> FocusedAndAbove(DrivenApp app)
    {
        var ids = new List<string>();
        try
        {
            var walker = app.Window.Automation.TreeWalkerFactory.GetControlViewWalker();
            for (var at = app.Window.Automation.FocusedElement(); at is not null && ids.Count < 40; at = walker.GetParent(at))
                ids.Add(at.Properties.AutomationId.ValueOrDefault ?? "");
        }
        catch { }
        return ids;
    }

    [UiFact]
    public void TheMapShowsUnderItsLines_AndTheWebsiteIsOutOfReach()
    {
        using var app = new DrivenApp(WithACurriculum, beforeLaunch: SeedAMap);
        app.SelectSection(Code, 1);
        WaitToShow(app, "sectionTabCoverage");
        Assert.False(Showing(app, "sectionTabProblems"), "Problems is in the bar with nothing to list");
        Assert.Equal(CoverageTabWording.Sentence("tabCoverage"), app.Find("sectionTabCoverage", "the Coverage tab").Name);

        // From the keyboard; the choice follows the focus or waits for Space, as the Problems tab's test measured.
        app.Find("sectionTabWebsite", "the Website tab").Focus();
        Keyboard.Type(VirtualKeyShort.RIGHT);
        Wait.UntilInputIsProcessed();
        if (!Retry.WhileFalse(() => Showing(app, "coverageLine-asOf"), TimeSpan.FromSeconds(3)).Result) Keyboard.Type(VirtualKeyShort.SPACE);
        WaitToShow(app, "coverageLine-asOf");
        Assert.StartsWith("Made when this section was last built, ", app.Find("coverageLine-asOf", "the map's date").Name);
        // Made in 2025, and the course's pages are new: a caution, said as one.
        WaitToShow(app, "coverageCaution");
        Assert.Equal(CoverageTabWording.Sentence("cautionLabel") + ": " + CoverageTabWording.Sentence("changedSince"),
                     app.Find("coverageCaution", "the caution").Name);
        string Loaded() => app.FindOrNull("coverageMakeAgainButton", TimeSpan.FromMilliseconds(300))?.Properties.ItemStatus.ValueOrDefault ?? "";
        Assert.True(Retry.WhileFalse(() => Loaded().StartsWith("loaded ", StringComparison.Ordinal), Patience).Result, "the map never loaded: " + Loaded());
        Assert.Contains($"map-{BuildId}.html", Loaded());
        Assert.Contains("looked at the Coverage tab: 1 map, 2 expectations, 1 not yet addressed", TrailOf(app));

        Assert.False(Showing(app, "previewWebView"));
        for (int press = 0; press < 25; press++)
        {
            Keyboard.Type(VirtualKeyShort.TAB);
            Wait.UntilInputIsProcessed();
            Assert.DoesNotContain("previewWebView", FocusedAndAbove(app));
        }

        app.ClickMiddleOf(app.Find("coverageWebView", "the map"));
        Assert.True(Retry.WhileFalse(() => TrailOf(app).Contains("did not open A9.9 from the Coverage tab: ", StringComparison.Ordinal), Patience).Result,
                    "the click was never told");
        // On a PC without Obsidian the tab says so in a line of its own instead.
        if (!Showing(app, "coverageLine-noObsidian"))
        {
            WaitToShow(app, "coverageClickLine");
            Assert.Equal(CoverageTabWording.Sentence("pageGone", code: "A9.9"), app.Find("coverageClickLine", "why nothing opened").Name);
        }

        app.ClickMiddleOf(app.Find("sectionTabWebsite", "the Website tab"));
        Assert.True(Retry.WhileFalse(() => !Showing(app, "coverageLine-asOf"), Patience).Result, "the map's lines stay over Website");
    }

    [UiFact]
    public void ACourseWithACurriculumAndNoMapShowsTheEmptyTab()
    {
        using var app = new DrivenApp(WithACurriculum);
        app.SelectSection(Code, 1);
        WaitToShow(app, "sectionTabCoverage");
        app.ClickMiddleOf(app.Find("sectionTabCoverage", "the Coverage tab"));
        WaitToShow(app, "coverageInsteadTitle");
        Assert.Equal(CoverageTabWording.Sentence("emptyTitle"), app.Find("coverageInsteadTitle", "the empty tab's title").Name);
        Assert.Equal(CoverageTabWording.Sentence("emptyDescription"), app.Find("coverageInsteadDescription", "the empty tab's words").Name);
        Assert.Equal(CoverageTabWording.Sentence("makeTheMap"), app.Find("coverageMakeAgainButton", "Make the Map").Name);
        Assert.False(Showing(app, "coverageWebView"));
        Assert.Contains("looked at the Coverage tab: no map made yet", TrailOf(app));
    }
}
