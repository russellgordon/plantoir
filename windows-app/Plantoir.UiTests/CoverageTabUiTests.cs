using System.Text;
using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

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
    internal const string Code = "MPM2D";
    private const string BuildId = "20261112T190405Z-ab12cd34";
    private static readonly TimeSpan Patience = DrivenApp.LongEnough;
    private static readonly UTF8Encoding Utf8 = new(false);

    /// <summary>Section 1 of a course whose Curriculum folder holds one expectation.</summary>
    internal static void WithACurriculum(string courses)
    {
        string course = EndToEnd.WriteCourse(courses, Code, "Maths", new[] { "Concepts", "Curriculum" });
        Directory.CreateDirectory(Path.Combine(course, "Curriculum"));
        File.WriteAllText(Path.Combine(course, "Curriculum", "A1.1.md"), "---\ntitle: A1.1\n---\nAn expectation.\n", Utf8);
    }

    /// <summary>Where the working folder's builds of section 1 go.</summary>
    private static string SectionOutput(string workspace) => BuildOutputLocation.ForSection(
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Plantoir", "builds",
                     FolderContainers.FolderIdentifier(workspace)), Code, 1);

    /// <summary>An old map whose whole page is one link, to a code whose page has gone since.</summary>
    internal static void SeedAMap(string workspace)
    {
        string section = SectionOutput(workspace);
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

    /// <summary>
    /// The same map, made an hour ago of a course whose pages are two hours old,
    /// with what it was made with in its record: nothing has changed since.
    /// </summary>
    private static void SeedAMapThatIsUpToDate(string workspace)
    {
        SeedAMap(workspace);
        string course = Path.Combine(workspace, "courses", Code);
        DateTime then = DateTime.UtcNow.AddHours(-2);
        var names = new JsonArray();
        foreach (string path in Directory.EnumerateFileSystemEntries(course, "*", SearchOption.AllDirectories))
        {
            if (File.Exists(path)) { File.SetCreationTimeUtc(path, then); File.SetLastWriteTimeUtc(path, then); }
            else { Directory.SetCreationTimeUtc(path, then); Directory.SetLastWriteTimeUtc(path, then); }
        }
        foreach (string path in Directory.EnumerateFileSystemEntries(course))
            if (!Path.GetFileName(path).StartsWith('.')) names.Add(JsonValue.Create(Path.GetFileName(path)));

        string about = Path.Combine(SectionOutput(workspace), CoverageTab.FolderName, CoverageTab.RecordName);
        var record = JsonNode.Parse(File.ReadAllText(about))!;
        record["startedNs"] = (DateTime.UtcNow.AddHours(-1) - DateTime.UnixEpoch).Ticks * 100;
        record["topNames"] = names;
        record["madeWith"] = JsonNode.Parse("""
            {"marks": {"chosen": null, "used": []}, "curriculum": {"chosen": null, "used": ["Curriculum"]},
             "classPages": {"chosen": null, "used": ["All Classes"]}, "takenOut": {"shared": [], "perSection": []}}
            """);
        File.WriteAllText(about, record.ToJsonString(), Utf8);
    }

    /// <summary>On the screen, and laid out: on a page just made an element is in the tree, and not marked off screen, while its box is still empty.</summary>
    private static bool Showing(DrivenApp app, string id)
    {
        try { return app.FindOrNull(id, TimeSpan.FromMilliseconds(200)) is { } found && !found.IsOffscreen && !found.BoundingRectangle.IsEmpty; }
        catch { return false; }
    }

    private static void WaitToShow(DrivenApp app, string id) =>
        Assert.True(Retry.WhileFalse(() => Showing(app, id), Patience).Result, $"{id} never showed");

    /// <summary>
    /// Whether the map shows, its tab pressed when it does not. Asked again and
    /// again: a section's page may be made anew just after it opened, and one
    /// look then says that the OLD page shows the map.
    /// </summary>
    /// <param name="presses">How often the tab was pressed: more than once is printed, as the page may then have gone back to Website.</param>
    private static bool TheMapShows(DrivenApp app, ref int presses)
    {
        if (Showing(app, "coverageLine-asOf")) return true;
        if (++presses > 1) Console.WriteLine($"The Coverage tab is pressed {presses} times before the map shows.");
        app.ClickOnceShown("sectionTabCoverage", "the Coverage tab");
        return Showing(app, "coverageLine-asOf");
    }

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

    /// <summary>UI Automation's own number for what has the keyboard, which tells apart two controls with no name; empty when a look names nothing.</summary>
    private static int[] WhatHasTheKeyboard(DrivenApp app)
    {
        try { return app.Window.Automation.FocusedElement()?.Properties.RuntimeId.ValueOrDefault ?? []; }
        catch { return []; }
    }

    /// <summary>
    /// Presses Tab once, and waits until the keyboard is on another control. What had it is read
    /// before the press until a look names it: an unanswered look would differ from every later one.
    /// </summary>
    private static void PressTabUntilTheKeyboardMoves(DrivenApp app, int press)
    {
        int[] before = [];
        DrivenApp.Until(() => (before = WhatHasTheKeyboard(app)).Length > 0, $"nothing had the keyboard before Tab {press}");
        string from = string.Join(" in ", FocusedAndAbove(app));
        Keyboard.Type(VirtualKeyShort.TAB);
        bool hasMoved = Retry.WhileFalse(() => WhatHasTheKeyboard(app) is { Length: > 0 } now && !now.SequenceEqual(before), Patience).Result;
        Assert.True(hasMoved, $"Tab {press} did not move the keyboard from {from}; it is now on {string.Join(" in ", FocusedAndAbove(app))}");
    }

    /// <summary>Until the keyboard is, or is no longer, in the control of <paramref name="id"/>; a look that names nothing says neither.</summary>
    private static void WaitForTheKeyboard(DrivenApp app, string id, bool isThere) =>
        Assert.True(Retry.WhileFalse(() => FocusedAndAbove(app) is { Count: > 0 } path && path.Contains(id) == isThere, Patience).Result,
                    $"the keyboard is {(isThere ? "not in" : "still in")} {id}: {string.Join(" in ", FocusedAndAbove(app))}");

    [UiFact]
    public void TheMapShowsUnderItsLines_AndTheWebsiteIsOutOfReach()
    {
        using var app = new DrivenApp(WithACurriculum, beforeLaunch: SeedAMap);
        app.SelectSection(Code, 1);
        WaitToShow(app, "sectionTabCoverage");
        Assert.False(Showing(app, "sectionTabProblems"), "Problems is in the bar with nothing to list");
        Assert.Equal(CoverageTabWording.Sentence("tabCoverage"), app.Find("sectionTabCoverage", "the Coverage tab").Name);

        // From the keyboard, the bar entered with Tab as a teacher enters it: a tab given the
        // keyboard by UI Automation, in a bar never entered, does not answer the arrow keys.
        // The choice follows the arrow; no Space is needed.
        app.BringToFront();
        app.Find("sectionTabWebsite", "the Website tab").Focus();
        WaitForTheKeyboard(app, "sectionTabWebsite", isThere: true);
        Keyboard.TypeSimultaneously(VirtualKeyShort.SHIFT, VirtualKeyShort.TAB);
        WaitForTheKeyboard(app, "sectionTabWebsite", isThere: false);
        Keyboard.Type(VirtualKeyShort.TAB);
        WaitForTheKeyboard(app, "sectionTabWebsite", isThere: true);
        Keyboard.Type(VirtualKeyShort.RIGHT);
        WaitForTheKeyboard(app, "sectionTabCoverage", isThere: true);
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

        app.ClickOnceShown("coverageWebView", "the map");
        Assert.True(Retry.WhileFalse(() => TrailOf(app).Contains("did not open A9.9 from the Coverage tab: ", StringComparison.Ordinal), Patience).Result,
                    "the click was never told");
        // On a PC without Obsidian the tab says so in a line of its own instead.
        if (!Showing(app, "coverageLine-noObsidian"))
        {
            WaitToShow(app, "coverageClickLine");
            Assert.Equal(CoverageTabWording.Sentence("pageGone", code: "A9.9"), app.Find("coverageClickLine", "why nothing opened").Name);
        }

        app.ClickOnceShown("sectionTabWebsite", "the Website tab");
        Assert.True(Retry.WhileFalse(() => !Showing(app, "coverageLine-asOf"), Patience).Result, "the map's lines stay over Website");
    }

    /// <summary>
    /// Ruling 269.6: a folder taken out of the website in Course Settings, and
    /// straight on to the section, brings the line about settings, drawn as a
    /// caution; Undo, chosen with the tab showing, puts the folder back and shows
    /// the course's settings, and the line is gone from the section's map.
    /// </summary>
    [UiFact]
    public void AFolderTakenOutOfTheWebsite_IsSaidOnTheMap_AndUndoTakesTheLineAway()
    {
        using var app = new DrivenApp(WithACurriculum, beforeLaunch: SeedAMapThatIsUpToDate);
        app.SelectSection(Code, 1);
        WaitToShow(app, "sectionTabCoverage");
        app.ClickOnceShown("sectionTabCoverage", "the Coverage tab");
        WaitToShow(app, "coverageLine-asOf");
        string Caution() => app.FindOrNull("coverageCaution", TimeSpan.FromMilliseconds(200)) is { IsOffscreen: false } line ? line.Name : "";
        // Long enough for the walk that would have said something: the map loads after it is asked for.
        Assert.True(Retry.WhileFalse(() => (app.FindOrNull("coverageMakeAgainButton", TimeSpan.FromMilliseconds(300))?.Properties.ItemStatus.ValueOrDefault ?? "")
                                               .StartsWith("loaded ", StringComparison.Ordinal), Patience).Result, "the map never loaded");
        Assert.Equal("", Caution());

        app.SelectCourse(Code);
        app.Find("row:Shared folders (all sections):Concepts", "the shared folder Concepts").AsListBoxItem().Select();
        app.Find("remove:Shared folders (all sections)", "the minus under the shared folders").AsButton().Invoke();
        app.SelectSection(Code, 1);
        WaitToShow(app, "sectionTabCoverage");
        string expected = CoverageTabWording.Sentence("cautionLabel") + ": " + CoverageTabWording.Sentence("settingsChangedSince");
        int presses = 0;
        Assert.True(Retry.WhileFalse(() => TheMapShows(app, ref presses) && Caution() == expected, Patience).Result, $"the caution reads \"{Caution()}\"");

        EndToEnd.PressEditItemOnceLit(app, "editUndo", "Undo");
        // An Undo shows where its step was made (UndoResultShown): here the course's settings.
        app.Find("row:Shared folders (all sections):Concepts", "the shared folder Concepts, put back");
        app.SelectSection(Code, 1);
        WaitToShow(app, "sectionTabCoverage");
        presses = 0;
        Assert.True(Retry.WhileFalse(() => TheMapShows(app, ref presses) && Caution() == "", Patience).Result, $"after Undo the map {(Showing(app, "coverageLine-asOf") ? "shows" : "does not show")} and the caution reads \"{Caution()}\"");
    }

    /// <summary>
    /// #838, on a laid-out window: the bar, the map's lines and its button stay
    /// inside the window with the map under them, at its smallest size and when
    /// it is wide and short.
    /// </summary>
    [UiFact]
    public void TheBarAndTheMapsLinesStayInTheWindowAtEverySize()
    {
        using var app = new DrivenApp(WithACurriculum, beforeLaunch: SeedAMap);
        app.SelectSection(Code, 1);
        WaitToShow(app, "sectionTabCoverage");
        app.ClickOnceShown("sectionTabCoverage", "the Coverage tab");
        WaitToShow(app, "coverageLine-asOf");
        WaitToShow(app, "coverageWebView");

        // Asked for less than the window's minimum (900 by 600 epx, #542), so it is given that.
        foreach (var (width, height) in new[] { (400, 400), (1500, 400) })
        {
            app.Window.Patterns.Transform.Pattern.Resize(width, height);
            WindowMinimumUiTests.Settle(app.Window);
            var window = app.Window.BoundingRectangle;
            System.Drawing.Rectangle Inside(string id)
            {
                WaitToShow(app, id);
                var box = app.Find(id, id).BoundingRectangle;
                Assert.True(box.Width > 0 && box.Height > 0, $"{id} has no size in {window}");
                Assert.True(box.Left >= window.Left - 1 && box.Top >= window.Top - 1 && box.Right <= window.Right + 1 && box.Bottom <= window.Bottom + 1,
                            $"{id} is outside the window: {box} in {window}");
                return box;
            }
            int barEnds = Math.Max(Inside("sectionTabWebsite").Bottom, Inside("sectionTabCoverage").Bottom);
            var date = Inside("coverageLine-asOf");
            var button = Inside("coverageMakeAgainButton");
            var map = Inside("coverageWebView");
            Assert.True(barEnds <= Math.Min(date.Top, button.Top) + 1, $"the bar ends at {barEnds}, over the map's lines at {date} and {button}");
            Assert.True(Math.Max(date.Bottom, button.Bottom) <= map.Top + 1, $"the map at {map} covers its lines at {date} and {button}");
        }
    }

    [UiFact]
    public void ACourseWithACurriculumAndNoMapShowsTheEmptyTab()
    {
        using var app = new DrivenApp(WithACurriculum);
        app.SelectSection(Code, 1);
        WaitToShow(app, "sectionTabCoverage");
        app.ClickOnceShown("sectionTabCoverage", "the Coverage tab");
        WaitToShow(app, "coverageInsteadTitle");
        Assert.Equal(CoverageTabWording.Sentence("emptyTitle"), app.Find("coverageInsteadTitle", "the empty tab's title").Name);
        Assert.Equal(CoverageTabWording.Sentence("emptyDescription"), app.Find("coverageInsteadDescription", "the empty tab's words").Name);
        Assert.Equal(CoverageTabWording.Sentence("makeTheMap"), app.Find("coverageMakeAgainButton", "Make the Map").Name);
        Assert.False(Showing(app, "coverageWebView"));
        Assert.Contains("looked at the Coverage tab: no map made yet", TrailOf(app));
    }

    private static void PressMakeAgain(DrivenApp app)
    {
        Assert.True(Retry.WhileFalse(() => app.FindOrNull("coverageMakeAgainButton", TimeSpan.FromMilliseconds(300)) is { IsEnabled: true }, Patience).Result,
                    "Make the Map Again is greyed");
        app.Find("coverageMakeAgainButton", "Make the Map Again").AsButton().Invoke();
    }

    private static bool IsAlive(int processId)
    {
        try { using var process = System.Diagnostics.Process.GetProcessById(processId); return !process.HasExited; }
        catch (ArgumentException) { return false; }
    }

    /// <summary>
    /// #811: Make the Map Again pressed with Space greys itself, and the
    /// keyboard goes to Coverage in the bar, which shows its focus ring; Tab
    /// goes on from there, and never stops on the greyed button.
    /// </summary>
    [UiFact]
    public void PressedFromTheKeyboard_TheGreyedButtonGivesTheKeyboardToItsTab()
    {
        using var app = new DrivenApp(WithACurriculum, beforeLaunch: SeedAMap);
        PressMakeAgainWithSpace(app);
        for (int press = 0; press < 5; press++)
        {
            PressTabUntilTheKeyboardMoves(app, press + 1);
            Assert.DoesNotContain("coverageMakeAgainButton", FocusedAndAbove(app));
        }
        app.SelectCourse(Code);   // leaving the section ends the build
    }

    /// <summary>#811: from where that press left the keyboard, the arrow keys move along the bar, although the tab was chosen with the mouse.</summary>
    [UiFact]
    public void AfterThatPress_TheArrowKeysMoveAlongTheBar()
    {
        using var app = new DrivenApp(WithACurriculum, beforeLaunch: SeedAMap);
        PressMakeAgainWithSpace(app);
        Keyboard.Type(VirtualKeyShort.LEFT);
        WaitForTheKeyboard(app, "sectionTabWebsite", isThere: true);
        app.SelectCourse(Code);
    }

    /// <summary>Coverage chosen with the mouse, then Make the Map Again pressed with Space; the keyboard is on the Coverage tab after it.</summary>
    private static void PressMakeAgainWithSpace(DrivenApp app)
    {
        app.SelectSection(Code, 1);
        WaitToShow(app, "sectionTabCoverage");
        app.ClickOnceShown("sectionTabCoverage", "the Coverage tab");
        WaitToShow(app, "coverageLine-asOf");
        // A build that goes on, and has not come to its map.
        File.WriteAllText(Path.Combine(app.WorkspacePath, "preview.ps1"),
            "if ($args -contains '--stop') { exit 0 }\r\nStart-Sleep -Seconds 600", Utf8);

        Assert.True(Retry.WhileFalse(() => app.FindOrNull("coverageMakeAgainButton", TimeSpan.FromMilliseconds(300)) is { IsEnabled: true }, Patience).Result,
                    "Make the Map Again is greyed");
        app.BringToFront();
        app.Find("coverageMakeAgainButton", "Make the Map Again").Focus();
        WaitForTheKeyboard(app, "coverageMakeAgainButton", isThere: true);
        Keyboard.Type(VirtualKeyShort.SPACE);
        Assert.True(Retry.WhileFalse(() => app.FindOrNull("coverageMakeAgainButton", TimeSpan.FromMilliseconds(300)) is { IsEnabled: false }, Patience).Result,
                    "the press did not grey the button");
        WaitForTheKeyboard(app, "sectionTabCoverage", isThere: true);
        WaitToShow(app, "coverageLine-making");
    }

    /// <summary>
    /// Make the Map Again, with a stand-in for the launcher: a start that
    /// cannot go ahead is said in the tab and in no dialog; the next press runs
    /// one build, whose map takes the old one's place with the teacher still on
    /// the tab; and leaving the section ends that build.
    /// </summary>
    [UiFact]
    public void MakeTheMapAgainRunsOneBuildInTheBackground_AndLeavingEndsIt()
    {
        const string NewId = "20261113T080000Z-ef56ab78";
        using var app = new DrivenApp(WithACurriculum, beforeLaunch: SeedAMap);
        app.SelectSection(Code, 1);
        WaitToShow(app, "sectionTabCoverage");
        app.ClickOnceShown("sectionTabCoverage", "the Coverage tab");
        WaitToShow(app, "coverageLine-asOf");

        string launcher = Path.Combine(app.WorkspacePath, "preview.ps1");
        File.Move(launcher, launcher + ".aside");
        PressMakeAgain(app);
        WaitToShow(app, "coverageLine-refusedReason");
        Assert.Equal(CoverageTabWording.Sentence("refusedReason", reason: ScriptRunner.FolderIsMissingAPiece),
                     app.Find("coverageLine-refusedReason", "why it could not").Name);
        Assert.Null(app.OpenDialog());

        // The new map is ready beside the old one; the stand-in puts its record in place, says so, and goes on running.
        string section = SectionOutput(app.WorkspacePath), coverage = Path.Combine(section, CoverageTab.FolderName);
        string scratch = app.Scratch("coverage-stand-in");
        Directory.CreateDirectory(scratch);
        string record = Path.Combine(coverage, CoverageTab.RecordName), next = Path.Combine(scratch, "about.json");
        string runs = Path.Combine(scratch, "runs.txt");
        File.WriteAllText(next, File.ReadAllText(record).Replace(BuildId, NewId), Utf8);
        File.Copy(Path.Combine(coverage, $"map-{BuildId}.html"), Path.Combine(coverage, $"map-{NewId}.html"));
        string Quoted(string path) => "'" + path.Replace("'", "''") + "'";
        File.WriteAllText(launcher, string.Join("\r\n",
            "if ($args -contains '--stop') { exit 0 }",
            $"Add-Content -LiteralPath {Quoted(runs)} -Value $PID",
            $"[IO.File]::WriteAllText({Quoted(Path.Combine(section, CoverageTab.BuildIdName))}, '{NewId}')",
            $"Copy-Item -LiteralPath {Quoted(next)} -Destination {Quoted(record)} -Force",
            $"Write-Host 'PLANTOIR_PROBLEMS: {{\"course\": \"{Code}\", \"section\": 1, \"buildId\": \"{NewId}\", \"rows\": 0}}'",
            "Start-Sleep -Seconds 600"), Utf8);

        PressMakeAgain(app);
        Assert.True(Retry.WhileFalse(() => TrailOf(app).Contains(CoverageTabTrail.ByKey["madeAgain"], StringComparison.Ordinal), TimeSpan.FromSeconds(60)).Result,
                    "the map was not made again: " + TrailOf(app));
        // The trail's line comes a moment before the new map's lines are drawn.
        Assert.True(Retry.WhileFalse(() => Showing(app, "coverageLine-asOf"), Patience).Result, "the new map's date never showed");
        Assert.True(app.Find("sectionTabCoverage", "the Coverage tab").Patterns.SelectionItem.Pattern.IsSelected.Value, "the teacher was taken off the Coverage tab");
        Assert.False(Showing(app, "coverageLine-refusedReason"));
        Assert.Null(app.OpenDialog());
        Assert.False(app.Find("coverageMakeAgainButton", "Make the Map Again").IsEnabled, "a second build could be asked for while the first runs");
        Assert.True(Retry.WhileFalse(() => (app.Find("coverageMakeAgainButton", "Make the Map Again").Properties.ItemStatus.ValueOrDefault ?? "")
                        .Contains($"map-{NewId}.html", StringComparison.Ordinal), Patience).Result, "the new map never took the old one's place");
        int build = int.Parse(Assert.Single(File.ReadAllLines(runs)));
        Assert.True(IsAlive(build), "the stand-in ended by itself");

        app.SelectCourse(Code);
        Assert.True(Retry.WhileFalse(() => !IsAlive(build), TimeSpan.FromSeconds(60)).Result, "the build runs on after its section was left");
        Assert.Single(File.ReadAllLines(runs));
    }
}
