using System.Text.Json.Nodes;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;
using Plantoir.Mcp;

namespace Plantoir.Tests;

/// <summary>
/// Only some of a change was made (#1068; page four, drawings 25b and 25c; the
/// mac's <c>ChangeLeftPartWayTests</c>): what the teacher reads, the banner
/// that stays, the tries Plantoir goes on making, and a later change of the
/// same pages. <c>shared-rules.json</c> →
/// <c>undo.savesOfSeveralPages.whenPuttingBackFails</c>.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class ChangeLeftPartWayTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private const string Code = "ICS3U";
    private readonly string _root = Directory.CreateTempSubdirectory("plantoir-1068c").FullName;
    private readonly System.Collections.Concurrent.ConcurrentQueue<string> _trail = new();
    private readonly List<ChangesLeftPartWay> _registries = [];
    private string _folder = "";
    private UndoForThisProcess _list = null!;

    // ---- Computed properties -------------------------------------------------------

    private static JsonNode Rule => ContractLoader.LoadJson("shared-rules.json")["undo"]!["savesOfSeveralPages"]!["whenPuttingBackFails"]!;
    private string ClassFolder => Path.Combine(_folder, "courses", Code, "section1", "All Classes");
    private static SaveThatStopped.WhatWasAsked TheUnit => new("Unit 3", false) { IsAWholeUnit = true };

    // ---- Initializer ---------------------------------------------------------------

    public ChangeLeftPartWayTests()
    {
        CourseActivity.Reset();
        LayOut();
    }

    public void Dispose()
    {
        foreach (ChangesLeftPartWay registry in _registries) registry.ForgetAll();
        CourseActivity.Reset();
        try { Directory.Delete(_root, recursive: true); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    // ---- Helpers ---------------------------------------------------------------------

    /// <summary>A fresh working folder: unit 1 has three hidden pages, Day 1 to Day 3 (<c>aLaterChange.howToRun</c>).</summary>
    private void LayOut() => LayOut([1, 2, 3]);

    private void LayOut(int[] days, bool published = false)
    {
        _folder = Path.Combine(_root, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(ClassFolder);
        File.WriteAllText(Path.Combine(_folder, Workspace.MarkerLauncher), "# marker");
        File.WriteAllText(Path.Combine(_folder, "deploy.ps1"), "# marker");
        File.WriteAllText(Path.Combine(_folder, "courses", Code, "course_config.json"), """
            {"course_code": "ICS3U", "course_name": "A course", "num_sections": 1, "section_numbers": [1],
             "per_section_folders": ["All Classes"], "per_section_files": [], "unit_word": "Unit",
             "deploy_target": "netlify", "deploy_folder_path": ""}
            """);
        foreach (int day in days)
            File.WriteAllText(PageOf(day), $"---\npublish: {(published ? "true" : "false")}\ncreated: 2026-09-{6 + day * 2:00}T07:00:00.000-0400\n---\nBody of day {day}.\n");
        _list = new UndoForThisProcess(Path.Combine(_root, "undo-" + Guid.NewGuid().ToString("N")), line => _trail.Enqueue(line.Words));
    }

    private string PageOf(int day) => Path.Combine(ClassFolder, $"Unit 1, Day {day}.md");

    private List<int> PublishedDays() => [.. Enumerable.Range(1, 3).Where(day => !PageFrontmatter.IsDraft(File.ReadAllText(PageOf(day)), 1))];

    private AssistWorkspace TheWorkspace(EverythingStaysInUse? door = null, AssistSurface surface = AssistSurface.Menu, UndoForThisProcess? list = null) =>
        new(_folder, new FakeLauncher()) { Surface = surface, Patience = EverythingStaysInUse.Brief, UndoList = list ?? _list, UndoSeams = door?.Seams };

    private ChangesLeftPartWay Registry(TimeSpan? every = null)
    {
        var registry = every is { } pause ? new ChangesLeftPartWay { KeepsTryingEvery = pause } : new ChangesLeftPartWay();
        _registries.Add(registry);
        return registry;
    }

    /// <summary>The unit published with the door of <c>startOfYear.leftPartWayCases</c>, so Day 1 alone is published.</summary>
    private async Task<ChangeLeftPartWay> TheUnitHalfDone(EverythingStaysInUse door)
    {
        AssistRefusal refusal = await Assert.ThrowsAsync<AssistRefusal>(
            () => TheWorkspace(door).ApplyWholeUnit(Code, 1, unit: 1, publishing: true, preview: false));
        Assert.Equal([1], PublishedDays());
        return Assert.IsType<ChangeLeftPartWay>(refusal.LeftPartWay);
    }

    /// <summary>Waits for something another thread does, and fails when it never does.</summary>
    private static async Task Until(Func<bool> isSo, string otherwise)
    {
        // The look that finds it so is the answer: looked at again, a try may have begun.
        for (int look = 0; look < 500; look++)
        {
            if (isSo()) return;
            await Task.Delay(20);
        }
        Assert.Fail(otherwise);
    }

    private static EverythingStaysInUse TheDoor() => new(fileInUseAtSwap: 1, putBackFailsAt: 0);

    /// <summary>The change a contract case names.</summary>
    private static SaveThatStopped.Change ChangeOf(JsonNode testCase)
    {
        bool isAWholeUnit = testCase["isAWholeUnit"]?.GetValue<bool>() ?? false;
        var asked = new SaveThatStopped.WhatWasAsked(testCase["what"]?.ToString() ?? "", !isAWholeUnit && IsSeveral(testCase))
        {
            IsAWholeUnit = isAWholeUnit, IsFromASheet = testCase["fromASheet"]?.GetValue<bool>() ?? false,
            IsUntickedAtDeploy = testCase["untickedAtDeploy"]?.GetValue<bool>() ?? false,
        };
        return testCase["change"]!.ToString() switch
        {
            "published" => new SaveThatStopped.Change.Published(asked),
            "hidden" => new SaveThatStopped.Change.Hidden(asked),
            "madeReady" => new SaveThatStopped.Change.MadeReady(Code, 1),
            "duplicated" => new SaveThatStopped.Change.Duplicated(),
            "madeRoom" => new SaveThatStopped.Change.MadeRoom(1),
            "reDated" => new SaveThatStopped.Change.ReDated(1),
            "added" => new SaveThatStopped.Change.Added(testCase["count"]?.GetValue<int>() ?? 1),
            string other => throw new Xunit.Sdk.XunitException($"no change called {other}"),
        };
    }

    /// <summary>The pages a <c>titleCases</c> case says the step changes; when it says none, two for several pages or a unit, and none known for one.</summary>
    private static string[] PagesChangedBy(JsonNode testCase)
    {
        if (testCase["pagesChanged"] is JsonArray pages) return [.. pages.Select(page => page!.ToString())];
        return IsOnePageByName(testCase) ? [] : ["One", "Two"];
    }

    /// <summary>The case of one page asked for by its name, with nothing known of the step.</summary>
    private static bool IsOnePageByName(JsonNode testCase) =>
        testCase["pagesChanged"] is null && testCase["isAWholeUnit"] is null
        && testCase["what"] is not null && !IsSeveral(testCase);

    /// <summary>Whether the case names several pages together, not a unit or a page.</summary>
    private static bool IsSeveral(JsonNode testCase) =>
        testCase["what"]?.ToString() is SaveThatStopped.PagesYouTicked or SaveThatStopped.PagesYouNamed
            or "The classes you unticked" or "The meetings you unticked";

    /// <summary>The contract's title for a change, in the course's own word.</summary>
    private static string TheTitle(string key, string noun = "class", string nouns = "classes") =>
        Rule["wording"]![key]!.ToString().Replace("{nouns}", nouns, StringComparison.Ordinal).Replace("{noun}", noun, StringComparison.Ordinal);

    /// <summary>One of the eight changes of rulings 223.6 and 223.8, as it is asked for.</summary>
    /// <param name="Rows">The rows but the last, which never changes.</param>
    private sealed record Asked(string Title, AssistSurface Surface, bool StartsPublished, Func<AssistWorkspace, Task> Ask, string[] Rows);

    private static readonly string[] OneOfThree = ["Done: 1 page", "Still to do: 2 pages"];

    private static Task TwoPages(AssistWorkspace workspace, bool hiding) =>
        workspace.Apply(workspace.PlanPublish(Code, 1, ["Unit 1, Day 1", "Unit 1, Day 2"], draft: hiding, publishes: !hiding), preview: false);

    private static Task MakeRoom(AssistWorkspace workspace)
    {
        workspace.ApplyInsertClasses(workspace.PlanInsertClasses(Code, 1, unit: 1, atDay: 2, count: 1));
        return Task.CompletedTask;
    }

    private static Task ReDate(AssistWorkspace workspace)
    {
        workspace.ApplyReDate(workspace.PlanReDate(Code, 1, Timetable.Parse("Block F,\nOct-13,1\nOct-14,2\nOct-15,3\n", "F", 2026), [], []));
        return Task.CompletedTask;
    }

    private static Task Duplicate(AssistWorkspace workspace)
    {
        workspace.ApplyDuplicateClass(workspace.PlanDuplicateClass(Code, 1, "Unit 1, Day 1"));
        return Task.CompletedTask;
    }

    private static Task AddThreeClasses(AssistWorkspace workspace)
    {
        workspace.ApplyAddClasses(workspace.PlanAddClasses(Code, 1, 2, workspace.DayToCarryOnFrom(Code, 1, 2), 3));
        return Task.CompletedTask;
    }

    private static List<Asked> EveryOtherChange() =>
    [
        new(TheTitle("onlySomeTickedPublished"), AssistSurface.Menu, false, workspace => TwoPages(workspace, hiding: false),
            ["Published: 1 page", "Hidden: 1 page"]),
        new(TheTitle("onlySomeTickedHidden"), AssistSurface.Menu, true, workspace => TwoPages(workspace, hiding: true),
            ["Hidden: 1 page", "Published: 1 page"]),
        new(TheTitle("onlySomeNamedPublished"), AssistSurface.LocalWindow, false, workspace => TwoPages(workspace, hiding: false),
            ["Published: 1 page", "Hidden: 1 page"]),
        new(TheTitle("onlySomeNamedHidden"), AssistSurface.LocalWindow, true, workspace => TwoPages(workspace, hiding: true),
            ["Hidden: 1 page", "Published: 1 page"]),
        new(TheTitle("onlyPartlyDuplicated"), AssistSurface.LocalWindow, false, Duplicate, OneOfThree),
        new(TheTitle("roomOnlyPartlyMade"), AssistSurface.Menu, false, MakeRoom, OneOfThree),
        new(TheTitle("onlySomeReDated"), AssistSurface.Menu, false, ReDate, OneOfThree),
        new(TheTitle("severalOnlyPartlyAdded"), AssistSurface.LocalWindow, false, AddThreeClasses, OneOfThree),
    ];

    /// <summary>The section meets every second day from the first class, which the new classes and the moved ones land on.</summary>
    private void RememberTheTimetable()
    {
        var dates = new List<DateOnly>();
        for (int meeting = 0; meeting < 10; meeting++) dates.Add(new DateOnly(2026, 9, 8).AddDays(meeting * 2));
        Assert.True(TimetableMemory.Write(_folder, Code, 1, dates, "typed in by hand", new DateOnly(2026, 9, 8),
                                          new UndoStepMaker("sheet", "rememberTimetable"),
                                          new UndoForThisProcess(Path.Combine(_root, "undo-" + Guid.NewGuid().ToString("N")), null)));
    }

    /// <summary>The refusal of a change stopped by <paramref name="door"/>.</summary>
    private async Task<AssistRefusal> Stopped(Asked asked, EverythingStaysInUse door) =>
        await Assert.ThrowsAsync<AssistRefusal>(() => asked.Ask(TheWorkspace(door, asked.Surface)));

    /// <summary>What the rows say, but the last.</summary>
    private static List<string> RowsSaid(ChangeLeftPartWay left)
    {
        var said = new List<string>();
        foreach (ChangeLeftPartWay.Row row in left.Rows)
            if (row.Label != ChangeLeftPartWay.LikelyCause) said.Add($"{row.Label}: {row.Value}");
        return said;
    }

    /// <summary>Every file beside the classes, by name, the hidden ones among them.</summary>
    private SortedDictionary<string, string> EveryPage()
    {
        var pages = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (string file in Directory.GetFiles(ClassFolder)) pages[Path.GetFileName(file)] = File.ReadAllText(file);
        return pages;
    }

    // ---- Functions: the words ----------------------------------------------------------

    [Fact]
    public void TheWordsAreTheContracts()
    {
        JsonObject words = Rule["wording"]!.AsObject();
        Assert.Equal(words.Count, ChangeLeftPartWay.ByKey.Count);
        foreach ((string key, JsonNode? said) in words) Assert.Equal(said!.ToString(), ChangeLeftPartWay.ByKey[key]);
        Assert.Equal(TimeSpan.FromSeconds(Rule["banner"]!["keepsTryingEverySeconds"]!.GetValue<int>()), ChangesLeftPartWay.Current.KeepsTryingEvery);
    }

    [Fact]
    public void TheRowsAreTheContracts()
    {
        var changes = new Dictionary<string, SaveThatStopped.Change>
        {
            ["published"] = new SaveThatStopped.Change.Published(TheUnit), ["hidden"] = new SaveThatStopped.Change.Hidden(TheUnit),
            ["madeReady"] = new SaveThatStopped.Change.MadeReady(Code, 1), ["duplicated"] = new SaveThatStopped.Change.Duplicated(),
            ["madeRoom"] = new SaveThatStopped.Change.MadeRoom(1), ["reDated"] = new SaveThatStopped.Change.ReDated(1),
            ["added"] = new SaveThatStopped.Change.Added(3),
        };
        Assert.Equal(changes.Keys.Order(), Rule["saidFor"]!.AsObject().Select(pair => pair.Key).Order());
        foreach ((string key, SaveThatStopped.Change change) in changes)
        {
            Assert.NotEmpty(ChangeLeftPartWay.TitleOf(change, ClassNoun.Class, ["One", "Two"]));
            var expected = Rule["rows"]![key]!.AsArray().Select(word => ChangeLeftPartWay.ByKey[word!.ToString()]);
            Assert.Equal(expected, ChangeLeftPartWay.RowsOf(change, new UndoStanding(["a/One.md"], ["a/Two.md"]), ["One", "Two"], anotherProgramWrote: false).Select(row => row.Label));
            // A row with no page is left out.
            Assert.Equal(2, ChangeLeftPartWay.RowsOf(change, new UndoStanding(["a/One.md"], []), ["One", "Two"], anotherProgramWrote: false).Count);
        }
    }

    /// <summary>Every change has its own title, in the course's own word (<c>titleCases</c>).</summary>
    [Fact]
    public void EveryChangeHasItsOwnTitle()
    {
        JsonArray cases = Rule["titleCases"]!.AsArray();
        Assert.True(cases.Count >= 30, $"only {cases.Count} titleCases");
        foreach (JsonNode? each in cases)
        {
            ClassNoun noun = each!["noun"]?.ToString() == "meeting" ? ClassNoun.Meeting : ClassNoun.Class;
            Assert.Equal(each["expect"]!.ToString(), ChangeLeftPartWay.TitleOf(ChangeOf(each), noun, PagesChangedBy(each)));
        }
    }

    /// <summary>One page alone: both causes of Windows, or another program's change when its version is there (<c>onWindows.onePageCauseCases</c>, ruling 225.6), and no other row.</summary>
    [Fact]
    public void TheCauseOfOnePageAloneIsWindowsOwn()
    {
        JsonNode here = Rule["onWindows"]!;
        Assert.Equal(here["driveDisconnectedOrPageInUse"]!.ToString(), ChangeLeftPartWay.DriveDisconnectedOrPageInUse);
        JsonArray cases = here["onePageCauseCases"]!.AsArray();
        Assert.Equal(4, cases.Count);
        foreach (JsonNode? each in cases)
        {
            var asked = new SaveThatStopped.WhatWasAsked("Unit 3, Day 1", false);
            SaveThatStopped.Change change = each!["change"]!.ToString() == "hidden" ? new SaveThatStopped.Change.Hidden(asked) : new SaveThatStopped.Change.Published(asked);
            string expected = each["expect"]!.ToString() == "driveOrAnotherProgram" ? ChangeLeftPartWay.DriveOrAnotherProgram : here[each["expect"]!.ToString()]!.ToString();
            ChangeLeftPartWay.Row row = Assert.Single(ChangeLeftPartWay.RowsOf(change, new UndoStanding(["a/Unit 3, Day 1.md"], []), ["Unit 3, Day 1"],
                                                                              each["anotherProgramsVersion"]!.GetValue<bool>()));
            Assert.Equal((ChangeLeftPartWay.LikelyCause, expected), (row.Label, row.Value));
        }
    }

    // ---- Functions: the table (ruling 224.1) ---------------------------------------------

    private static string AppSource(string file) =>
        File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", file)).Replace("\r\n", "\n");

    /// <summary>A publish or a hide is a row for each page with what it is now (<c>table.cases</c>), and no fact names a page.</summary>
    [Fact]
    public void TheTableIsTheContracts()
    {
        JsonNode table = Rule["table"]!;
        Assert.Equal(new[] { "pageColumn", "nowColumn" }, table["columns"]!.AsArray().Select(column => column!.ToString()));
        Assert.Equal(table["mostRowsShown"]!["windows"]!.GetValue<int>(), PageTableLayout.MostListRows);
        JsonArray cases = table["cases"]!.AsArray();
        Assert.True(cases.Count >= 3, $"only {cases.Count} table.cases");
        foreach (JsonNode? each in cases)
        {
            // Each page in a folder of its own, since two may have one name.
            IReadOnlyList<string> Paths(string key) =>
                [.. each![key]!.AsArray().Select((page, place) => $"courses/ICS3U/{key}{place}/{page}.md")];
            SaveThatStopped.Change change = each!["change"]!.ToString() == "published"
                ? new SaveThatStopped.Change.Published(TheUnit) : new SaveThatStopped.Change.Hidden(TheUnit);
            var standing = new UndoStanding(Paths("done"), Paths("toDo"));
            var left = new UndoLeftPartWay(1, 1, _folder, Code, 1) { StandingAtTheStop = standing };
            ChangeLeftPartWay said = ChangeLeftPartWay.Of(change, ClassNoun.Class, left, standing);
            Assert.True(said.IsSaidInATable);
            Assert.Equal(each["expect"]!.AsArray().Select(row => (row![0]!.ToString(), row[1]!.ToString())),
                         said.PageRows.Select(row => (row.Page, row.Now)));
            Assert.Equal(ChangeLeftPartWay.LikelyCause, Assert.Single(said.AsQuestion.Rows).Label);
            Assert.Equal(ChangeLeftPartWay.CanPutBackOrFinish, said.AsQuestion.Message);
        }
    }

    /// <summary>The pages ticked or named are a table as a unit is; every other change keeps its counts and has none.</summary>
    [Fact]
    public void OnlyAPublishOrAHideIsATable()
    {
        foreach (JsonNode? each in Rule["titleCases"]!.AsArray())
        {
            var standing = new UndoStanding(["a/One.md"], ["a/Two.md"]);
            string[] pages = PagesChangedBy(each!);
            var left = new UndoLeftPartWay(1, 1, _folder, Code, 1) { StandingAtTheStop = new UndoStanding([], [.. pages.Select(page => $"a/{page}.md")]) };
            ChangeLeftPartWay said = ChangeLeftPartWay.Of(ChangeOf(each!), ClassNoun.Class, left, standing);
            bool isPublishOrHide = each!["change"]!.ToString() is "published" or "hidden";
            bool isATable = isPublishOrHide && pages.Length > 1;
            Assert.True(isATable == said.IsSaidInATable, said.Title);
            Assert.Equal(isATable ? 2 : 0, said.PageRows.Count);
            Assert.Equal(isPublishOrHide ? 1 : 3, said.AsQuestion.Rows.Count);
        }
    }

    /// <summary>
    /// The list's height by its rows, 32 each, and the window's: eight rows
    /// whole, nine and forty the same with part of the ninth, and fewer in a
    /// window too short, so that the dialog's buttons stay on it.
    /// </summary>
    [Theory]
    [InlineData(3, 96)]
    [InlineData(8, 256)]
    [InlineData(9, 280)]
    [InlineData(40, 280)]
    public void EightRowsAndPartOfTheNextShow(int rows, double expected)
    {
        const double Taken = 190;
        double Tall(double window, double titleAndButtons) =>
            Math.Min(rows * PlanTableLayout.RowPitch, PageTableLayout.ListMostTall(window, titleAndButtons, Taken));
        Assert.Equal(expected, Tall(window: 900, titleAndButtons: 0));
        foreach (double window in new[] { 440.0, 483, 560, 600 })
            foreach (double titleAndButtons in new[] { 0.0, 170, 190 })
                Assert.True(Math.Max(170, titleAndButtons) + Taken + Tall(window, titleAndButtons) <= window, $"{rows} rows do not fit {window}");
    }

    /// <summary>One maker of the table, the missing pictures' too: the headings are outside the list that scrolls, and it draws no symbol. Read from source.</summary>
    [Fact]
    public void TheHeadingsAreOutsideTheListThatScrolls()
    {
        string table = AppSource("Views/PageListTable.cs");
        Assert.Contains("table.Children.Add(Heading);\n        table.Children.Add(List);", table);
        Assert.Contains("Grid.SetRow(Heading, 0);", table);
        Assert.Contains("Grid.SetRow(List, 1);", table);
        Assert.Contains("MaxHeight = PageTableLayout.MostListHeight,", table);
        Assert.DoesNotContain("List.Header", table);
        Assert.DoesNotContain("ScrollViewer", table);
        Assert.DoesNotMatch(@"\b(FontIcon|SymbolIcon|ImageIcon|BitmapIcon|PathIcon|InfoBar|Image)\b|Glyphs\.", table);
        Assert.Contains("new PageListTable(\"picturesMissing\", [report.ColumnHeading], pictures)", AppSource("Views/PicturesMissingDialog.cs"));
        Assert.DoesNotContain("new ListView", AppSource("Views/PicturesMissingDialog.cs"));
    }

    /// <summary>The Section menu's dialog puts the table in itself, and its window closing is Not Now, a button at work or not. Read from source.</summary>
    [Fact]
    public void TheTableIsInTheSameDialogAndItsWindowClosingIsNotNow()
    {
        string dialog = AppSource("Views/SectionVerbDialog.cs");
        Assert.Contains("ChangeLeftPartWayDialog.PutTheTableIn(body, left, \"sectionVerbLeftPartWay\") is { } table) KeepTheButtonsInView(body, table);", dialog);
        Assert.Contains("_window.Closed += TheWindowWent;", dialog);
        Assert.Contains("_window.Closed -= TheWindowWent;", dialog);
        Assert.Matches(@"_windowHasGone = true;\s*if \(_stage != Stage\.Working\) LeaveItForNow\(\);", dialog);
        Assert.Matches(@"if \(_windowHasGone\)\s*\{\s*_left = null;\s*ChangesLeftPartWay\.Current\.NotNow\(left\);\s*return;", dialog);
    }

    /// <summary>At Deploy, the hide of the classes unticked there is the table, before its sentences could be said, and nothing is deployed. Read from source.</summary>
    [Fact]
    public void TheHideAtDeployIsTheTableAndNothingIsDeployed()
    {
        string view = AppSource("Views/SectionDetailView.xaml.cs");
        int asked = view.IndexOf("if (hid?.LeftPartWay is { } left)", StringComparison.Ordinal);
        int said = view.IndexOf("Text = hid?.Summary ?? SectionVerbs.CouldNotBeDone", StringComparison.Ordinal);
        Assert.True(asked >= 0 && said > asked, "the joined names are said at Deploy");
        Assert.Matches(@"^[^}]*\}[^}]*ClassesDatedLater\.CancelledLine\([^}]*await _window\.ShowTheHideLeftPartWay\(_course, _sectionNumber, title, places, left\);\s*return LaterClassesAnswer\.Cancelled;",
                       view[asked..said]);
        string dialog = AppSource("Views/SectionVerbDialog.cs");
        Assert.Contains("DialogGate.ShowInTurnAsync(() => view._dialog,", dialog);
        Assert.Contains("window.Content?.XamlRoot, () => !window.IsClosed);\n        view.LeaveItForNow();", dialog);
    }

    /// <summary>
    /// Pages are counted, each once (<c>countCases</c>): the step is written on
    /// the list and stopped before its first file, the files are laid as the
    /// case has them now, and the count is read from the disk.
    /// </summary>
    [Fact]
    public void PagesAreCountedOnceEach()
    {
        JsonArray cases = Rule["countCases"]!.AsArray();
        Assert.True(cases.Count >= 5, $"only {cases.Count} countCases");
        foreach (JsonNode? each in cases)
        {
            string name = each!["name"]!.ToString();
            LayOut([]);
            var newNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string Place(JsonNode file) => Path.Combine(ClassFolder, file.ToString());
            string Relative(JsonNode file) => $"courses/{Code}/section1/All Classes/{file}";
            foreach (JsonNode? file in each["files"]!.AsArray())
            {
                if (file!["before"] is { } before) File.WriteAllText(Place(file["file"]!), before.ToString());
                if (file["newName"] is { } newName) newNames[Relative(file["file"]!)] = Relative(newName);
            }
            var step = new UndoActionStep(new UndoStepMaker("menu", "makeRoomForClasses"), _folder, Code, 1,
                door: new UndoDoor(_list.Journal, seams: new UndoSeams { StopsHere = (point, _) => point == "afterBegin" }));
            foreach (JsonNode? file in each["files"]!.AsArray())
            {
                if (file!["after"] is { } after) step.Write(Place(file["file"]!), after.ToString());
                else step.Remove(Place(file["file"]!));
            }
            Assert.Throws<UndoStepStoppedByATestException>(step.Make);
            foreach (JsonNode? file in each["files"]!.AsArray())
            {
                if (file!["now"] is { } now) File.WriteAllText(Place(file["file"]!), now.ToString());
                else File.Delete(Place(file["file"]!));
            }

            long seq = Assert.Single(_list.Journal.Read().Folded.Steps.Values).Step.Seq;
            UndoStanding standing = Assert.IsType<UndoStanding>(_list.Door().StandingOf(seq, _folder, [], newNames));
            Assert.True(each["done"]!.GetValue<int>() == standing.Done.Count, $"{name}: done {string.Join(", ", standing.Done)}");
            Assert.True(each["stillToDo"]!.GetValue<int>() == standing.StillToDo.Count, $"{name}: still to do {string.Join(", ", standing.StillToDo)}");
        }
    }

    [Fact]
    public void AsSentencesIsTheContracts()
    {
        JsonArray cases = Rule["asSentences"]!["cases"]!.AsArray();
        Assert.True(cases.Count >= 7, $"only {cases.Count} asSentences.cases");
        foreach (JsonNode? each in cases)
        {
            IReadOnlyList<string> Pages(string key) => [.. Enumerable.Range(1, each![key]!.GetValue<int>()).Select(number => $"courses/ICS3U/{key} {number}.md")];
            var left = new UndoLeftPartWay(1, 1, _folder, Code, 1) { IsOnAListOfItsOwn = each!["outside"]!.GetValue<bool>() };
            Assert.Equal(each["expect"]!.ToString(), ChangeLeftPartWay.Of(ChangeOf(each), ClassNoun.Class, left,
                                                                          new UndoStanding(Pages("done"), Pages("toDo")))!.AsSentences);
        }
    }

    /// <summary>Rulings 225.8 and 227.8: an assistant hears how many pages, never one of their names, and nothing of the front page.</summary>
    [Fact]
    public void AnAssistantIsToldHowManyPagesAndNeverTheirNames()
    {
        var standing = new UndoStanding(["courses/ICS3U/section1/All Classes/Unit 3, Day 1.md"], ["courses/ICS3U/Concepts/Worksheet.md"]);
        foreach (SaveThatStopped.Change change in new SaveThatStopped.Change[] { new SaveThatStopped.Change.Published(TheUnit), new SaveThatStopped.Change.Hidden(TheUnit) })
        {
            ChangeLeftPartWay said = ChangeLeftPartWay.Of(change, ClassNoun.Class, new UndoLeftPartWay(1, 1, _folder, Code, 1) { StandingAtTheStop = standing }, standing);
            foreach (string name in new[] { "Day 1", "Worksheet", "ront page" }) Assert.DoesNotContain(name, said.AsSentences);
            Assert.Contains(": 1 page. ", said.AsSentences);
            Assert.Contains("Worksheet", said.PageRows.Select(row => row.Page));
        }
    }

    /// <summary>
    /// What the window's server sends it is what the window reads, for every
    /// change and either word: the title, the rows and the page with a new name.
    /// </summary>
    [Fact]
    public void WhatIsSentIsWhatIsRead()
    {
        var newNames = new Dictionary<string, string> { ["a/Four.md"] = "a/Five.md" };
        UndoLeftPartWay Left(params string[] pages) => new(7, 11, _folder, Code, 1)
        {
            NewNames = newNames, StandingAtTheStop = new UndoStanding([], [.. pages.Select(page => $"a/{page}.md")]),
            MayBePutBackSilently = true, VersionsSeen = [new UndoVersionSeen("a/One.md", "abc")], PlantoirsOwn = ["A/ONE.MD|def"],
        };
        foreach (JsonNode? each in Rule["titleCases"]!.AsArray())
        {
            UndoLeftPartWay left = Left(PagesChangedBy(each!));
            ClassNoun noun = each!["noun"]?.ToString() == "meeting" ? ClassNoun.Meeting : ClassNoun.Class;
            ChangeLeftPartWay sent = ChangeLeftPartWay.Of(ChangeOf(each), noun, left, left.StandingAtTheStop)!;
            ChangeLeftPartWay read = Assert.IsType<ChangeLeftPartWay>(ChangeLeftPartWay.FromJson(JsonNode.Parse(sent.ToJson().ToJsonString())));
            Assert.Equal(each["expect"]!.ToString(), read.Title);
            Assert.Equal(sent.AsSentences, read.AsSentences);
            Assert.Equal(sent.NotMade.Title, read.NotMade.Title);
            Assert.Equal("a/Five.md", read.Left.NewNames["a/Four.md"]);
            Assert.True(read.Left.MayBePutBackSilently);
            Assert.Equal(left.VersionsSeen, read.Left.VersionsSeen);
            Assert.Equal(left.PlantoirsOwn, read.Left.PlantoirsOwn);
        }
        ChangeLeftPartWay ready = ChangeLeftPartWay.Of(new SaveThatStopped.Change.MadeReady(Code, 1), ClassNoun.Class, Left("One", "Two"), Left("One", "Two").StandingAtTheStop);
        Assert.Equal(ready.Title, ChangeLeftPartWay.FromJson(ready.ToJson())?.Title);
    }

    /// <summary>What may be put back with nothing said: never when another program's version is beside a page.</summary>
    [Fact]
    public void MayPutBackSilentlyIsTheContracts()
    {
        JsonArray cases = Rule["mayPutBackSilently"]!.AsArray();
        Assert.True(cases.Count >= 3);
        string page = PageOf(1), kept = Path.Combine(ClassFolder, "." + Path.GetFileName(page) + UndoSwap.StagedMarker + "7-apply-orig");
        byte[] before = "before"u8.ToArray(), after = "after"u8.ToArray();
        var changed = new Dictionary<string, (byte[]?, byte[]?)>(StringComparer.OrdinalIgnoreCase) { [page] = (before, after) };
        foreach (JsonNode? each in cases)
        {
            string beside = each!["keptBesideAPage"]!.ToString();
            File.WriteAllBytes(kept, beside == "somethingElse" ? "theirs"u8.ToArray() : before);
            Assert.Contains(beside, new[] { "nothing", "whatThePageHeldBefore", "somethingElse" });
            Assert.Equal(each["expect"]!.GetValue<bool>(), UndoLeftPartWay.HoldsNothingElse(beside == "nothing" ? [] : [kept], changed));
        }
        File.Delete(kept);
    }

    // ---- Functions: every other change, on a real course ---------------------------------

    /// <summary>
    /// The eight changes of rulings 223.6 and 223.8 stopped part of the way:
    /// the title, the rows, and what each button leaves. Put Everything Back
    /// leaves every page as it was, none new among them and none under another
    /// name; Finish leaves the pages of a change that never stopped.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EveryOtherChangeIsPutBackOrFinished(bool finishing)
    {
        foreach (Asked asked in EveryOtherChange())
        {
            LayOut([1, 2, 3], asked.StartsPublished);
            RememberTheTimetable();
            SortedDictionary<string, string> before = EveryPage();
            using EverythingStaysInUse door = TheDoor();
            AssistRefusal refusal = await Stopped(asked, door);
            Assert.StartsWith(asked.Title + " " + ChangeLeftPartWay.CanPutBackOrFinish, refusal.ForTheTeacher);
            ChangeLeftPartWay left = Assert.IsType<ChangeLeftPartWay>(refusal.LeftPartWay);
            Assert.Equal(asked.Title, left.Title);
            Assert.True(asked.Rows.SequenceEqual(RowsSaid(left)), $"{asked.Title} {string.Join(" ", RowsSaid(left))}");
            // Which page is which is the table's, for a publish or a hide.
            if (left.IsSaidInATable)
            {
                (string done, string stillToDo) = asked.StartsPublished ? ("Hidden", "Published") : ("Published", "Hidden");
                Assert.Equal(new[] { ("Unit 1, Day 1", done), ("Unit 1, Day 2", stillToDo) }, left.PageRows.Select(row => (row.Page, row.Now)));
            }
            Assert.NotEqual(before, EveryPage());

            door.LetGo();
            SortedDictionary<string, string> expected = before;
            if (finishing)
            {
                Assert.Null(await Registry().Finish(left));
                SortedDictionary<string, string> finished = EveryPage();
                LayOut([1, 2, 3], asked.StartsPublished);
                RememberTheTimetable();
                await asked.Ask(TheWorkspace(surface: asked.Surface));
                expected = EveryPage();
                Assert.NotEqual(before, expected);
                Assert.True(expected.SequenceEqual(finished), $"{asked.Title} finished: {string.Join(" | ", finished)}");
                continue;
            }
            Assert.Null(await Registry().PutEverythingBack(left));
            Assert.True(expected.SequenceEqual(EveryPage()), $"{asked.Title} put back: {string.Join(" | ", EveryPage())}");
        }
    }

    /// <summary>
    /// The numbers of a unit have a gap, so Make Room takes a file away: Day 4
    /// becomes Day 5. Stopped with the page under both names, it is one page,
    /// still to do.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task APageUnderBothItsNamesIsCountedOnce(bool finishing)
    {
        LayOut([1, 2, 4]);
        RememberTheTimetable();
        SortedDictionary<string, string> before = EveryPage();
        // Day 5 is written and Day 4 taken away; Day 4 is put back, and Day 5 cannot be.
        using var door = new EverythingStaysInUse(fileInUseAtSwap: 2, putBackFailsAt: 0);
        AssistRefusal refusal = await Assert.ThrowsAsync<AssistRefusal>(() => MakeRoom(TheWorkspace(door)));
        ChangeLeftPartWay left = Assert.IsType<ChangeLeftPartWay>(refusal.LeftPartWay);
        Assert.True(File.Exists(PageOf(4)) && File.Exists(PageOf(5)), string.Join(", ", EveryPage().Keys));
        Assert.Equal(["Still to do: 3 pages"], RowsSaid(left));
        // The same once the window has read it from its server.
        Assert.Equal("courses/ICS3U/section1/All Classes/Unit 1, Day 5.md",
                     ChangeLeftPartWay.FromJson(left.ToJson())!.Left.NewNames["courses/ICS3U/section1/All Classes/Unit 1, Day 4.md"]);

        door.LetGo();
        if (finishing)
        {
            Assert.Null(await Registry().Finish(left));
            Assert.Equal(["Unit 1, Day 1.md", "Unit 1, Day 2.md", "Unit 1, Day 3.md", "Unit 1, Day 5.md"], EveryPage().Keys.ToList());
            return;
        }
        Assert.Null(await Registry().PutEverythingBack(left));
        Assert.Equal(before, EveryPage());
    }

    /// <summary>A club reads its own word, in the dialog and on the banner; the model reads the class form.</summary>
    [Fact]
    public async Task AClubReadsItsOwnWord()
    {
        string settings = Path.Combine(_folder, "courses", Code, "course_config.json");
        File.WriteAllText(settings, File.ReadAllText(settings).Replace("\"num_sections\": 1,", "\"num_sections\": 1, \"class_noun\": \"meeting\","));
        using EverythingStaysInUse door = TheDoor();
        AssistRefusal refusal = await Assert.ThrowsAsync<AssistRefusal>(() => ReDate(TheWorkspace(door)));
        string title = TheTitle("onlySomeReDated", "meeting", "meetings");
        Assert.StartsWith(title + " " + ChangeLeftPartWay.CanPutBackOrFinish, refusal.ForTheTeacher);
        Assert.StartsWith(TheTitle("onlySomeReDated") + " " + ChangeLeftPartWay.CanPutBackOrFinish, refusal.Message);
        ChangeLeftPartWay left = Assert.IsType<ChangeLeftPartWay>(refusal.LeftPartWay);
        Assert.Equal(title, left.Title);
        Assert.Equal(title, left.AsItStandsNow().Title);
        Assert.Equal("The meetings were not re-dated.", left.NotMade.Title);
    }

    /// <summary>The step cannot be found again on its list: the title alone, and never that nothing was changed (<c>saidForNote</c>).</summary>
    [Fact]
    public void AStepThatCannotBeFoundAgainSaysItsTitleAlone()
    {
        var error = new UndoStepLeftPartWayException(new UndoRefusal(UndoRefusalKind.FileIsInUse), [], "a page is in use");
        AssistRefusal refusal = Assert.IsType<AssistRefusal>(
            TheWorkspace().RefusalForAChangeLeftPartWay(error, new SaveThatStopped.Change.MadeRoom(1), ClassNoun.Meeting));
        Assert.Equal(TheTitle("roomOnlyPartlyMade", "meeting", "meetings"), refusal.ForTheTeacher);
        Assert.Equal(TheTitle("roomOnlyPartlyMade"), refusal.Message);
        Assert.Null(refusal.LeftPartWay);
        // One page asked for: that page is named.
        AssistRefusal onePage = Assert.IsType<AssistRefusal>(TheWorkspace().RefusalForAChangeLeftPartWay(
            error, new SaveThatStopped.Change.Published(new("Unit 1, Day 1", false)), ClassNoun.Class));
        Assert.Equal("Plantoir could not finish publishing “Unit 1, Day 1”.", onePage.ForTheTeacher);
    }

    // ---- Functions: the change, the banner and the tries ---------------------------------

    /// <summary>The stop says what is so, and nothing of it is "Nothing was changed."; Finish makes the rest, as one step Undo takes back.</summary>
    [Fact]
    public async Task AUnitHalfPublishedIsFinishedAsOneStep()
    {
        using EverythingStaysInUse door = TheDoor();
        ChangeLeftPartWay left = await TheUnitHalfDone(door);
        Assert.Equal("Only some of Unit 1 was published.", left.Title);
        Assert.Equal(new ChangeLeftPartWay.PageRow[] { new("Unit 1, Day 1", "Published"), new("Unit 1, Day 2", "Hidden"), new("Unit 1, Day 3", "Hidden") }, left.PageRows);
        Assert.Equal(new FactsQuestionRow(ChangeLeftPartWay.LikelyCause, ChangeLeftPartWay.DriveOrAnotherProgram), Assert.Single(left.AsQuestion.Rows));
        ChangesLeftPartWay registry = Registry();

        // While the pages are still in use, the same message again.
        ChangeLeftPartWay? still = await registry.Finish(left);
        Assert.Equal(left.Title, Assert.IsType<ChangeLeftPartWay>(still).Title);
        Assert.Equal([1], PublishedDays());

        door.LetGo();
        Assert.Null(await registry.Finish(left));
        Assert.Equal([1, 2, 3], PublishedDays());
        Assert.Equal(UndoOutcomeKind.Undone, _list.Door().Undo().Kind);
        Assert.Empty(PublishedDays());
    }

    /// <summary>Not Now leaves the banner, and Plantoir puts everything back by itself once it can, never before.</summary>
    [Fact]
    public async Task TheBannerStaysUntilPlantoirHasPutEverythingBack()
    {
        using EverythingStaysInUse door = TheDoor();
        ChangeLeftPartWay left = await TheUnitHalfDone(door);
        ChangesLeftPartWay registry = Registry(TimeSpan.FromMilliseconds(20));
        int tries = 0;
        registry.Changed += () => Interlocked.Increment(ref tries);
        registry.NotNow(left);
        await Until(() => Volatile.Read(ref tries) > 6, "Plantoir does not try");
        Assert.NotNull(registry.ChangeOf(_folder, "ics3u", 1));
        Assert.Null(registry.ChangeOf(_folder, Code, 2));
        Assert.Equal([1], PublishedDays());

        door.LetGo();
        await Until(() => registry.ChangeOf(_folder, Code, 1) is null, "Plantoir stopped trying");
        Assert.Empty(PublishedDays());
        Assert.DoesNotContain(_list.Journal.Read().Folded.Steps.Values, step => step.IsOnTheList);
    }

    /// <summary>Nothing is tried, and the buttons are grey, while the course is being deployed.</summary>
    [Fact]
    public async Task NothingIsPutBackDuringADeploy()
    {
        using EverythingStaysInUse door = TheDoor();
        ChangeLeftPartWay left = await TheUnitHalfDone(door);
        door.LetGo();
        ChangesLeftPartWay registry = Registry();
        Assert.True(registry.CanBeSettledNow(left));
        using (CourseActivity.BeginPublish(_folder, Code, 1))
        {
            Assert.False(registry.CanBeSettledNow(left));
            Assert.NotNull(await registry.PutEverythingBack(left));
            Assert.Equal([1], PublishedDays());
        }
        Assert.Null(await registry.PutEverythingBack(left));
        Assert.Empty(PublishedDays());
    }

    /// <summary>The preview the change stopped is started at Not Now, once; a settled section is shown as it is.</summary>
    [Fact]
    public async Task ThePreviewOwedIsStartedOnce()
    {
        using EverythingStaysInUse door = TheDoor();
        ChangeLeftPartWay left = await TheUnitHalfDone(door) with { PreviewWasStopped = true };
        door.LetGo();
        ChangesLeftPartWay registry = Registry();
        int started = 0;
        bool? shownAsOwed = null;
        registry.StartThePreviewOwed = _ => started++;
        registry.ShowTheSectionAsItIsNow = change => { shownAsOwed = change.PreviewWasStopped; return Task.CompletedTask; };
        registry.NotNow(left);
        Assert.Equal(1, started);
        ChangeLeftPartWay waiting = registry.ChangeOf(_folder, Code, 1)!;
        Assert.Null(await registry.PutEverythingBack(waiting));
        Assert.Equal(1, started);
        Assert.False(shownAsOwed);
    }

    /// <summary>Finish on a step another window put back makes nothing, and says so as the ordinary stop.</summary>
    [Fact]
    public async Task FinishOnAStepPutBackElsewhereIsTheOrdinaryStop()
    {
        using EverythingStaysInUse door = TheDoor();
        ChangeLeftPartWay left = await TheUnitHalfDone(door);
        door.LetGo();
        Assert.Null(await Registry().PutEverythingBack(left));
        ChangeLeftPartWay after = Assert.IsType<ChangeLeftPartWay>(await Registry().Finish(left));
        Assert.True(after.WasPutBackElsewhere);
        Assert.Equal("Unit 1 was not published.", after.NotMade.Title);
    }

    /// <summary>An outside assistant's change is told as facts alone; the window's servers send it to the banner.</summary>
    [Theory]
    [InlineData(AssistSurface.Outside)]
    [InlineData(AssistSurface.LocalWindow)]
    [InlineData(AssistSurface.Menu)]
    public async Task TheAnswerCarriesItOnlyToPlantoirsOwnWindow(AssistSurface surface)
    {
        using EverythingStaysInUse door = TheDoor();
        CallToolResult result = await new PlantoirTools(TheWorkspace(door, surface)).PublishPages(
            Code, 1, new Progress<ProgressNotificationValue>(_ => { }), default, ["Unit 1"], preview: false);
        AssistToolAnswer answer = AssistToolAnswer.FromResult(result.Summary(), result.Meta);
        Assert.StartsWith("Only some of Unit 1 was published. ", answer.Summary);
        Assert.Equal(surface != AssistSurface.Outside, answer.Summary.Contains(ChangeLeftPartWay.CanPutBackOrFinish));
        Assert.Equal(surface != AssistSurface.Outside, answer.LeftPartWay is not null);
        if (answer.LeftPartWay is not { } sent) return;
        Assert.Equal(answer.Summary, sent.AsSentences);
        Assert.Equal((Code, 1), (sent.CourseCode, sent.Section));
        Assert.Null(ChangeLeftPartWay.FromJson(new JsonObject { ["seq"] = 1 }));
    }

    /// <summary>Another program saved a page at the moment of the stop: nothing is put back unsaid, and its version is kept where the teacher can see it.</summary>
    [Fact]
    public async Task AnotherProgramsVersionIsKeptUnderANameToSee()
    {
        const string Theirs = "Edited in Obsidian as the change went in.\n";
        using var door = new EverythingStaysInUse(fileInUseAtSwap: 1, putBackFailsAt: 0, anotherProgramSaves: (index, page) =>
        {
            if (index != 0) return;
            using var inPlace = new FileStream(page, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
            inPlace.Write(System.Text.Encoding.UTF8.GetBytes(Theirs));
            inPlace.SetLength(inPlace.Position);
        });
        ChangeLeftPartWay left = await TheUnitHalfDone(door);
        Assert.False(left.Left.MayBePutBackSilently);
        door.LetGo();
        Assert.NotNull((await Registry().PutEverythingBack(left))?.AnotherProgramsVersion);
        Assert.Empty(PublishedDays());
        string kept = Path.Combine(ClassFolder, "Unit 1, Day 1 (kept by Undo).md");
        Assert.Equal(Theirs, File.ReadAllText(kept));
        Assert.False(File.GetAttributes(kept).HasFlag(FileAttributes.Hidden), "File Explorer would not show the kept page");
        Assert.DoesNotContain(Directory.GetFiles(ClassFolder), file => file.Contains(UndoSwap.StagedMarker, StringComparison.Ordinal));
    }

    /// <summary>An error nothing expected ends the tries: the activity record says so, by its kind alone.</summary>
    [Fact]
    public async Task AnErrorThatEndsTheTriesIsWrittenDown()
    {
        using EverythingStaysInUse door = TheDoor();
        ChangeLeftPartWay left = await TheUnitHalfDone(door);
        door.LetGo();
        string trail = Path.Combine(_root, "trail.txt");
        ActivityTrail.SetCustomLogPathForTesting(trail);
        try
        {
            ChangesLeftPartWay registry = Registry(TimeSpan.FromMilliseconds(20));
            registry.ShowTheSectionAsItIsNow = _ => throw new InvalidOperationException("the system's own words");
            registry.NotNow(left);
            string Written()
            {
                if (!File.Exists(trail)) return "";
                // Shared, so a line can be written while the file is read.
                using var reader = new StreamReader(new FileStream(trail, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
                return reader.ReadToEnd();
            }
            await Until(() => Written().Contains("recording a change met an error settling a change that stopped: InvalidOperationException 0x", StringComparison.Ordinal),
                        "nothing is written down");
            Assert.DoesNotContain("the system's own words", Written());
        }
        finally { ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath); }
    }

    // ---- Functions: a later change of the same pages -------------------------------------

    /// <summary>Hiding is the same: only some of the unit was hidden, and some of its pages, the one already hidden among them, are hidden again.</summary>
    [Fact]
    public async Task HidingSomeOfThePagesAgainKeepsTheOneHiddenFirst()
    {
        await TheWorkspace().ApplyWholeUnit(Code, 1, unit: 1, publishing: true, preview: false);
        Assert.Equal([1, 2, 3], PublishedDays());
        using EverythingStaysInUse door = TheDoor();
        AssistRefusal refusal = await Assert.ThrowsAsync<AssistRefusal>(
            () => TheWorkspace(door).ApplyWholeUnit(Code, 1, unit: 1, publishing: false, preview: false));
        ChangeLeftPartWay left = Assert.IsType<ChangeLeftPartWay>(refusal.LeftPartWay);
        List<int> stillPublished = PublishedDays();
        Assert.Equal(2, stillPublished.Count);
        ChangesLeftPartWay registry = Registry();
        registry.NotNow(left);
        door.LetGo();

        // The page already hidden, and one that is not.
        int alreadyHidden = Enumerable.Range(1, 3).Single(day => !stillPublished.Contains(day));
        await new PlantoirTools(TheWorkspace()).UnpublishPages(Code, 1, new Progress<ProgressNotificationValue>(_ => { }), default,
                                                              [$"Unit 1, Day {alreadyHidden}", $"Unit 1, Day {stillPublished[0]}"]);
        Assert.Null(await registry.PutEverythingBack(left));
        Assert.Equal([stillPublished[1]], PublishedDays());
    }

    /// <summary>A try put Day 1 back while the later command was saving its copy of the course: Day 1 was asked for, so it is written with the others.</summary>
    [Fact]
    public async Task APageHiddenSinceItWasFoundRightIsWritten()
    {
        using EverythingStaysInUse door = TheDoor();
        ChangeLeftPartWay left = await TheUnitHalfDone(door);
        AssistWorkspace workspace = TheWorkspace();
        PublishPlan plan = workspace.PlanPublish(Code, 1, ["Unit 1, Day 1", "Unit 1, Day 2"]);
        Assert.Contains(plan.PagesFoundRight, page => page.Title == "Unit 1, Day 1");
        door.LetGo();
        Assert.Null(await Registry().PutEverythingBack(left));
        Assert.Empty(PublishedDays());
        await workspace.Apply(plan, preview: false);
        Assert.Equal([1, 2], PublishedDays());
    }

    /// <summary>Published again, and stopped part way again: the later one is settled first, and then nothing of either is left.</summary>
    [Fact]
    public async Task TwoChangesLeftPartWayAreSettledTheLaterFirst()
    {
        using EverythingStaysInUse firstDoor = TheDoor();
        ChangeLeftPartWay first = await TheUnitHalfDone(firstDoor);
        ChangesLeftPartWay registry = Registry();
        registry.NotNow(first);
        firstDoor.LetGo();
        using EverythingStaysInUse secondDoor = TheDoor();
        AssistRefusal refusal = await Assert.ThrowsAsync<AssistRefusal>(
            () => TheWorkspace(secondDoor).ApplyWholeUnit(Code, 1, unit: 1, publishing: true, preview: false));
        ChangeLeftPartWay second = Assert.IsType<ChangeLeftPartWay>(refusal.LeftPartWay);
        registry.NotNow(second);
        Assert.Equal([1, 2], PublishedDays());
        secondDoor.LetGo();

        Assert.NotNull(await registry.PutEverythingBack(first));
        Assert.Equal([1, 2], PublishedDays());
        Assert.Null(await registry.PutEverythingBack(second));
        Assert.Equal([1], PublishedDays());
        Assert.NotNull(registry.ChangeOf(_folder, Code, 1));
        Assert.Null(await registry.PutEverythingBack(first));
        Assert.Empty(PublishedDays());
        Assert.Null(registry.ChangeOf(_folder, Code, 1));
    }

    /// <summary>What the teacher does after Not Now is the newer wish, and is never taken back: the contract's own cases.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]   // the later change made by another Plantoir process, which the window told of the banner
    public async Task ALaterChangeIsNeverTakenBack(bool inAnotherProcess)
    {
        JsonArray cases = Rule["aLaterChange"]!["cases"]!.AsArray();
        Assert.True(cases.Count >= 7, $"only {cases.Count} cases");
        foreach (JsonNode? each in cases)
        {
            string name = each!["name"]!.ToString();
            LayOut();
            using EverythingStaysInUse door = TheDoor();
            ChangeLeftPartWay left = await TheUnitHalfDone(door);
            ChangesLeftPartWay registry = Registry();
            registry.NotNow(left);
            door.LetGo();

            UndoForThisProcess list = _list;
            if (inAnotherProcess)
            {
                list = new UndoForThisProcess(_list.Folder, line => _trail.Enqueue(line.Words));
                list.Door().TheTeacherIsTold(left.Left.Seq, left.Left.Process, left.Left.PlantoirsOwn);
            }
            var tools = new PlantoirTools(TheWorkspace(list: list));
            var progress = new Progress<ProgressNotificationValue>(_ => { });
            foreach ((string what, JsonNode? days) in each["then"]!.AsObject())
            {
                string[] pages = [.. days!.AsArray().Select(day => $"Unit 1, Day {day}")];
                CallToolResult result = what == "publish"
                    ? await tools.PublishPages(Code, 1, progress, default, pages, preview: false)
                    : await tools.UnpublishPages(Code, 1, progress, default, pages);
                AssistToolAnswer later = AssistToolAnswer.FromResult(result.Summary(), result.Meta);
                Assert.True(later.LeftPartWay is null && later.SaveStopped is null, $"{name}: {later.Summary}");
            }
            switch (each["press"]!.ToString())
            {
                case "aTry":
                    registry = Registry(TimeSpan.FromMilliseconds(20));
                    registry.NotNow(left);
                    break;
                case "putEverythingBack": await registry.PutEverythingBack(left); break;
                case "finish": await registry.Finish(left); break;
                default: Assert.Fail($"{name}: nothing pressed"); break;
            }
            await Until(() => registry.ChangeOf(_folder, Code, 1) is null, $"{name}: the banner stays");
            Assert.True(each["expectPublished"]!.AsArray().Select(day => day!.GetValue<int>()).SequenceEqual(PublishedDays()),
                        $"{name}: published {string.Join(", ", PublishedDays())}");
            var steps = _list.Journal.Read().Folded.Steps.Values.ToList();
            Assert.False(steps.Any(step => step.IsInFlight), $"{name}: a step is still in flight");
            Assert.True(each["steps"]!.GetValue<int>() == steps.Count(step => step.State == UndoStepState.Done), $"{name}: the steps on the list");
            foreach (string file in Directory.GetFiles(ClassFolder))
                Assert.False(file.Contains(UndoSwap.StagedMarker, StringComparison.Ordinal), $"{name}: left hidden: {file}");
        }
        Assert.Contains(_trail, line => line.Contains("because a later change took its place; it is not judged again", StringComparison.Ordinal));
    }

    /// <summary>
    /// The next launch settles the step the last one left, and never takes a
    /// later change back either: Day 1 was found right by the later one.
    /// </summary>
    [Fact]
    public async Task ARelaunchKeepsTheLaterChange()
    {
        using EverythingStaysInUse door = TheDoor();
        ChangeLeftPartWay left = await TheUnitHalfDone(door);
        Registry().NotNow(left);
        door.LetGo();
        await new PlantoirTools(TheWorkspace()).PublishPages(Code, 1, new Progress<ProgressNotificationValue>(_ => { }), default,
                                                          ["Unit 1, Day 1", "Unit 1, Day 2"], preview: false);
        // The program that made them is gone.
        foreach (string segment in Directory.GetFiles(_list.Folder, "journal-*.jsonl"))
        {
            string made = File.ReadAllText(segment);
            Assert.Contains($"\"pid\":{Environment.ProcessId}", made);
            File.WriteAllText(segment, made.Replace($"\"pid\":{Environment.ProcessId}", $"\"pid\":{UndoScribe.AProcessThatIsGone}"));
        }
        var relaunched = new UndoForThisProcess(_list.Folder, null);
        relaunched.RecoverAtLaunch();
        Assert.Equal([1, 2], PublishedDays());
        Assert.DoesNotContain(relaunched.Journal.Read().Folded.Steps.Values, step => step.IsInFlight);
    }

    /// <summary>
    /// The pages found right are in a step's begin only while an earlier step
    /// is in flight, and a value that cannot be read never makes the step
    /// unreadable (<c>file-formats.json</c> → <c>undoJournal.stepKeys.foundRight</c>).
    /// </summary>
    [Fact]
    public async Task FoundRightIsWrittenWhenItMattersAndReadLeniently()
    {
        Assert.NotNull(ContractLoader.LoadJson("file-formats.json")["undoJournal"]!["stepKeys"]!["foundRight"]);
        var progress = new Progress<ProgressNotificationValue>(_ => { });
        string Lines() => string.Concat(Directory.GetFiles(_list.Folder, "journal-*.jsonl").Select(File.ReadAllText));

        await new PlantoirTools(TheWorkspace()).PublishPages(Code, 1, progress, default, ["Unit 1, Day 1"], preview: false);
        await new PlantoirTools(TheWorkspace()).PublishPages(Code, 1, progress, default, ["Unit 1, Day 1", "Unit 1, Day 2"], preview: false);
        Assert.Equal([1, 2], PublishedDays());
        Assert.DoesNotContain("foundRight", Lines());

        LayOut();
        using EverythingStaysInUse door = TheDoor();
        Registry().NotNow(await TheUnitHalfDone(door));
        door.LetGo();
        await new PlantoirTools(TheWorkspace()).PublishPages(Code, 1, progress, default, ["Unit 1, Day 1", "Unit 1, Day 2"], preview: false);
        string begin = Assert.Single(Lines().Split('\n'), line => line.Contains("\"foundRight\""));
        UndoStep step = Assert.IsType<UndoStep>(UndoFormat.Parse(begin).Step);
        Assert.Equal(["courses/ICS3U/section1/All Classes/Unit 1, Day 1.md"], step.FoundRight);

        JsonObject odd = JsonNode.Parse(begin)!.AsObject();
        JsonObject oddStep = odd["foundRight"] is null ? odd["step"]!.AsObject() : odd;
        oddStep["foundRight"] = 7;
        UndoStep oddlyRead = Assert.IsType<UndoStep>(UndoFormat.Parse(odd.ToJsonString()).Step);
        Assert.True(oddlyRead.Readable);
        Assert.Empty(oddlyRead.FoundRight);
    }
}
