using System.Text.Json.Nodes;
using ModelContextProtocol;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;
using Xunit;
using Page = Plantoir.Core.Assist.AssistWorkspace.MenuPage;
using RowId = Plantoir.Core.Models.PageTickTree.RowId;

namespace Plantoir.Tests;

/// <summary>
/// The tree of boxes in Publish Pages… and Hide Pages… (#900), from
/// <c>contracts/class-planning.json</c> → <c>pagesToTick</c>: the mac's
/// <c>PageTickTreeTests</c>, twin by twin. The drawn boxes are pressed in
/// <c>PublishAUnitUiTests</c>.
/// </summary>
public class PageTickTreeTests
{
    private static JsonNode Contract => ContractLoader.LoadJson("class-planning.json")["pagesToTick"]!;

    private static DateOnly? DateOf(JsonNode? text) => text is null ? null : DateOnly.Parse(text.ToString());

    /// <summary>A case's pages: the generated ones first, then its own.</summary>
    private static List<Page> PagesOf(JsonNode testCase)
    {
        var made = new List<Page>();
        if (testCase["generate"] is { } generate)
        {
            string folder = generate["folder"]!.ToString();
            for (int day = 1; day <= (int)generate["days"]!; day++)
            {
                string title = $"Unit {(int)generate["unit"]!}, Day {day}";
                made.Add(new Page($"{folder}/{title}", title, folder, true, null));
            }
        }
        foreach (var raw in testCase["pages"]!.AsArray())
            made.Add(new Page(raw!["name"]!.ToString(), raw["title"]!.ToString(), raw["folder"]!.ToString(),
                              (bool)raw["isClass"]!, DateOf(raw["date"])));
        return made;
    }

    private static string Said(PageTickTree.BoxState state) => state.ToString().ToLowerInvariant();

    private static string[] Strings(JsonNode? array) => array?.AsArray().Select(item => item!.ToString()).ToArray() ?? Array.Empty<string>();

    private static void AssertTree(JsonArray expected, IReadOnlyList<PageTickTree.Row> rows, IReadOnlySet<string> ticked, string name)
    {
        var groups = rows.Where(row => row.IsGroup).ToList();
        Assert.True(expected.Select(node => node!["id"]!.ToString()).SequenceEqual(groups.Select(row => row.Id.Key)),
                    $"{name}: groups {string.Join(" | ", groups.Select(row => row.Id.Key))}");
        for (int index = 0; index < groups.Count; index++)
        {
            var (node, row) = (expected[index]!, groups[index]);
            Assert.Equal(node["group"]!.ToString(), row.Title);
            Assert.True(node["state"]!.ToString() == Said(PageTickTree.StateOf(row, ticked)), $"{name}: {row.Id.Key}'s box");
            // Subfolders first, then the pages.
            Assert.Equal(row.Children!.OrderBy(child => child.IsGroup ? 0 : 1).Select(child => child.Id), row.Children!.Select(child => child.Id));
            Assert.Equal(Strings(node["pages"]), row.Children!.Where(child => !child.IsGroup).Select(child => child.Id.Key));
            AssertTree(node["groups"]?.AsArray() ?? new JsonArray(), row.Children!, ticked, name);
        }
    }

    /// <summary>The mac's testEveryCaseIsTheContracts.</summary>
    [Fact]
    public void EveryCaseIsTheContracts()
    {
        var cases = Contract["cases"]!.AsArray();
        Assert.True(cases.Count >= 15, $"only {cases.Count} cases");
        int checks = 0;
        foreach (var testCase in cases)
        {
            string name = testCase!["name"]!.ToString();
            var offered = PagesOf(testCase);
            string search = testCase["search"]!.ToString();
            var groups = PageTickTree.Groups(offered, ClassPlanningContractTests.NamingOf(testCase, "term"), testCase["course"]!.ToString(),
                                             PageTickChoice.NamesIn(ClassPageSchemes.NounReading(testCase["noun"]?.ToString())));
            var rows = PageTickTree.Rows(groups, search);
            var ticked = Strings(testCase["ticked"]).ToHashSet();
            int[] Counted(PageTickTree.Row row) => new[] { PageTickTree.Count(row.EveryPageName, ticked), row.EveryPageName.Count };

            if (testCase["expectTree"] is JsonArray tree) { checks++; AssertTree(tree, rows, ticked, name); }
            if (testCase["expectGroupCount"] is { } groupCount) { checks++; Assert.Equal((int)groupCount, rows.Count); }
            if (testCase["expectNotShownTicked"] is { } notShown)
            {
                checks++;
                Assert.Equal((int)notShown, PageTickTree.TickedButNotShown(offered, ticked, search));
            }
            foreach (var (key, count) in testCase["expectCounts"]?.AsObject() ?? new JsonObject())
            {
                checks++;
                Assert.Equal(count!.AsArray().Select(number => (int)number!), Counted(PageTickTree.RowWithId(RowId.Group(key), rows)!));
            }
            foreach (var click in testCase["clicks"]?.AsArray() ?? new JsonArray())
            {
                string key = click!["group"]!.ToString();
                var row = PageTickTree.RowWithId(RowId.Group(key), rows) ?? throw new Xunit.Sdk.XunitException($"{name}: {key} is not drawn");
                ticked = PageTickTree.Pressing(row.ShownPageNames, ticked);
                checks++;
                if (click["expectTicked"] is { } expected)
                    Assert.True(ticked.SetEquals(Strings(expected)), $"{name}: after {key}: {string.Join(" | ", ticked)}");
                if (click["expectTickedCount"] is { } tickedCount) Assert.Equal((int)tickedCount, ticked.Count);
                if (click["expectState"] is { } state) Assert.Equal(state.ToString(), Said(PageTickTree.StateOf(row, ticked)));
                if (click["expectCount"] is JsonArray counted) Assert.Equal(counted.Select(number => (int)number!), Counted(row));
            }
            if (testCase["expectSent"] is { } sent) { checks++; Assert.Equal(Strings(sent), PageTickTree.NamesToSend(offered, ticked)); }
            if (testCase["expectSentCount"] is { } sentCount) { checks++; Assert.Equal((int)sentCount, PageTickTree.NamesToSend(offered, ticked).Count); }
        }
        Assert.True(checks >= 50, $"the cases have stopped being read: {checks} checks");
    }

    /// <summary>The mac's testTheCurrentUnitOpensAsTheContractSays (rulings of 2026-11-14 and 220.8).</summary>
    [Fact]
    public void TheCurrentUnitOpensAsTheContractSays()
    {
        var cases = Contract["whenTheSheetOpens"]!["cases"]!.AsArray();
        Assert.True(cases.Count >= 12, $"only {cases.Count} cases");
        foreach (var testCase in cases)
        {
            var naming = ClassPlanningContractTests.NamingOf(testCase!, "term");
            var classes = new List<Page>();
            var offered = new List<Page>();
            foreach (var raw in testCase!["classes"]!.AsArray())
            {
                string title = raw!["name"]!.ToString();
                var page = new Page("section1/All Classes/" + title, title, "section1/All Classes", true, DateOf(raw["date"]));
                classes.Add(page);
                if ((bool)raw["offered"]!) offered.Add(page);
            }
            var groups = PageTickTree.Groups(offered, naming, "ICS3U", PageTickChoice.NamesIn(ClassNoun.Class));
            var open = PageTickTree.OpenAtFirst(groups, classes, naming, DateOnly.Parse(testCase["today"]!.ToString()));
            Assert.True(open.SetEquals(Strings(testCase["expectUnfolded"]).Select(RowId.Group)),
                        $"{testCase["name"]}: {string.Join(" | ", open.Select(id => id.Key))}");
        }
    }

    /// <summary>The mac's testTheGroupNamesAreTheWordingTheContractNames: each noun's two names, each in its own place.</summary>
    [Theory]
    [InlineData(ClassNoun.Class, "menuPageGroupOtherClasses", "menuPageGroupAllClasses")]
    [InlineData(ClassNoun.Meeting, "menuPageGroupOtherClassesForAMeeting", "menuPageGroupAllClassesForAMeeting")]
    public void TheGroupNamesAreTheWordingTheContractNames(ClassNoun noun, string otherClasses, string allClasses)
    {
        var wording = ContractLoader.LoadJson("assist-wording.json")["wording"]!;
        var names = PageTickChoice.NamesIn(noun);
        Assert.Equal(wording[otherClasses]!.ToString(), names.OtherClasses);
        Assert.Equal(wording[allClasses]!.ToString(), names.AllClasses);
        foreach (string name in new[] { names.OtherClasses, names.AllClasses })
        {
            Assert.Equal(noun == ClassNoun.Meeting, name.Contains("meeting"));
            Assert.Equal(noun == ClassNoun.Class, name.Contains("class"));
        }
    }

    // ---- What one dialog holds ---------------------------------------------

    private static Page Class(string title, DateOnly? date = null) =>
        new("section1/All Classes/" + title, title, "section1/All Classes", true, date);

    /// <summary>Unit 1's classes, one a day from 8 September 2026, and some concept pages.</summary>
    private static PageTickChoice AUnit(int classes, int concepts)
    {
        var pages = new List<Page>();
        for (int day = 1; day <= classes; day++) pages.Add(Class($"Unit 1, Day {day}", new DateOnly(2026, 9, 7 + day)));
        for (int page = 1; page <= concepts; page++) pages.Add(new Page($"Concepts/Page {page}", $"Page {page}", "Concepts", false, null));
        return new PageTickChoice(pages, pages.Where(page => page.IsClass).ToList(), ClassPageNaming.Standard, ClassNoun.Class,
                                  "ICS3U", new DateOnly(2026, 9, 8));
    }

    private static readonly RowId Unit1 = RowId.Group("unit 1");
    private static readonly RowId Concepts = RowId.Group("folder Concepts");

    /// <summary>The mac's testTheTreeIsBuiltFromTheRowsInTheCoursesWords: a club's meetings are one group, named for meetings, and it starts open (ruling 220.8).</summary>
    [Fact]
    public void TheTreeIsBuiltInTheCoursesWordsAndAClubsMeetingsStartOpen()
    {
        var pages = new[] { Class("Week 2", new DateOnly(2026, 9, 16)), Class("Week 1", new DateOnly(2026, 9, 9)),
                            new Page("Concepts/Loops", "Loops", "Concepts", false, null) };
        var choice = new PageTickChoice(pages, pages[..2], new ClassPageNaming("Week", ClassPageScheme.Numbered), ClassNoun.Meeting,
                                        "CODING", new DateOnly(2026, 9, 10));
        Assert.Equal(new[] { AssistWording.MenuPageGroupAllClassesForAMeeting, "Concepts" }, choice.Rows.Select(row => row.Title));
        Assert.Equal(new[] { "section1/All Classes/Week 1", "section1/All Classes/Week 2" }, choice.Rows[0].ShownPageNames);
        Assert.True(choice.Open.SetEquals(new[] { RowId.Group("all classes") }), "a club's meetings do not start open");
        Assert.Equal(4, choice.Drawn.Count);   // the group and its two meetings, then Concepts, closed
    }

    /// <summary>The mac's testAUnitsBoxTicksEveryPageAndTheTrailCountsIt.</summary>
    [Fact]
    public void AUnitsBoxTicksEveryPageAndTheTrailCountsIt()
    {
        var choice = AUnit(classes: 3, concepts: 1);
        choice.TickPage("section1/All Classes/Unit 1, Day 2", true);
        Assert.Equal(PageTickTree.BoxState.Mixed, choice.StateOf(Unit1));
        Assert.Equal("1 page ticked", choice.Counts);
        choice.PressGroup(Unit1);
        Assert.Equal(PageTickTree.BoxState.On, choice.StateOf(Unit1));
        Assert.Equal(3, choice.NamesToSend.Count);
        Assert.DoesNotContain("Concepts/Page 1", choice.NamesToSend);
        Assert.Equal("3 pages ticked, 2 by a group's box", choice.Counts);   // Day 2 was ticked by hand
        // Setting a page's box to what it already is (as drawing does) is no change.
        Assert.False(choice.TickPage("section1/All Classes/Unit 1, Day 3", true));
        Assert.Equal("3 pages ticked, 2 by a group's box", choice.Counts);
        choice.TickPage("section1/All Classes/Unit 1, Day 3", false);
        Assert.Equal(PageTickTree.BoxState.Mixed, choice.StateOf(Unit1));
        Assert.Equal("2 pages ticked, 1 by a group's box", choice.Counts);
        choice.PressGroup(Unit1);
        Assert.Equal("3 pages ticked, 2 by a group's box", choice.Counts);
        choice.PressGroup(Unit1);
        Assert.Empty(choice.Ticked);
        Assert.Equal("0 pages ticked", choice.Counts);
    }

    /// <summary>The mac's testABoxIsReadOverEveryPageUnderItShownOrNot.</summary>
    [Fact]
    public void ABoxIsReadOverEveryPageUnderItShownOrNot()
    {
        var choice = AUnit(classes: 3, concepts: 1);
        choice.SearchFor("Day 1");
        choice.PressGroup(Unit1);
        Assert.Equal(new[] { "section1/All Classes/Unit 1, Day 1" }, choice.NamesToSend);
        Assert.Equal(PageTickTree.BoxState.Mixed, choice.StateOf(Unit1));
        Assert.Equal(AssistWording.MenuPageGroupTickedCount(1, 3), choice.CountLine(Unit1));
        choice.PressGroup(Unit1);
        Assert.Empty(choice.Ticked);
        Assert.Equal(PageTickTree.BoxState.Off, choice.StateOf(Unit1));
        Assert.Equal(AssistWording.MenuPageGroupTickedCount(0, 3), choice.CountLine(Unit1));
        // A folder the search does not draw is never changed.
        choice.PressGroup(Concepts);
        Assert.Empty(choice.Ticked);
        choice.SearchFor("");
        choice.PressGroup(Unit1);
        Assert.Equal(PageTickTree.BoxState.On, choice.StateOf(Unit1));
    }

    /// <summary>The mac's testTheSearchOpensItsGroupsAndClearingItPutsThemBack.</summary>
    [Fact]
    public void TheSearchOpensItsGroupsAndClearingItPutsThemBack()
    {
        var choice = AUnit(classes: 3, concepts: 2);
        choice.SetOpen(Unit1, false);
        choice.SetOpen(Concepts, true);
        choice.SearchFor("Day");
        Assert.True(choice.Open.SetEquals(new[] { Unit1, Concepts }));
        choice.SearchFor("Day 2");
        Assert.Equal(new[] { Unit1, RowId.Page("section1/All Classes/Unit 1, Day 2") }, choice.Drawn);
        choice.SearchFor("");
        Assert.True(choice.Open.SetEquals(new[] { Concepts }), "clearing the search did not put the open groups back");
        Assert.Equal(new[] { Unit1, Concepts, RowId.Page("Concepts/Page 1"), RowId.Page("Concepts/Page 2") }, choice.Drawn);
    }

    /// <summary>The mac's testATickedPageTheSearchHidesIsSaid.</summary>
    [Fact]
    public void ATickedPageTheSearchHidesIsSaid()
    {
        var choice = AUnit(classes: 3, concepts: 1);
        choice.PressGroup(Unit1);
        Assert.Equal(0, choice.TickedButNotShown);
        choice.SearchFor("Day 2");
        Assert.Equal(2, choice.TickedButNotShown);
        Assert.Equal(3, choice.NamesToSend.Count);
        var wording = ContractLoader.LoadJson("assist-wording.json")["wording"]!;
        Assert.Equal(wording["menuTickedButNotShown"]!.ToString(), AssistWording.MenuTickedButNotShown(2));
        Assert.Equal(wording["menuTickedButNotShownOnePage"]!.ToString(), AssistWording.MenuTickedButNotShown(1));
    }

    // ---- From a real course ------------------------------------------------

    private static string ACourse(bool hidden, params (string Title, string Date, bool? Hidden)[] classes)
    {
        string folder = Directory.CreateTempSubdirectory("plantoir-tick-tree").FullName;
        ClassPlanningContractTests.ScratchCourse(folder, ClassPageNaming.Standard, new JsonArray(), null);
        foreach (var (title, date, itsOwn) in classes)
            File.WriteAllText(Path.Combine(folder, "courses", "ICS3U", "section1", "All Classes", title + ".md"),
                              $"---\ntitle: {title}\npublish: {((itsOwn ?? hidden) ? "false" : "true")}\ncreated: {date}T07:00:00.000-0400\n---\n\n{title}\n");
        return folder;
    }

    private static PageTickChoice ChoiceIn(string folder, bool publishing, DateOnly today)
    {
        var found = new AssistWorkspace(folder, new FakeLauncher()) { Surface = AssistSurface.Menu }.PagesToTick("ICS3U", 1, publishing);
        return new PageTickChoice(found.Offered, found.Classes, ClassPageNaming.Standard, ClassNoun.Class, "ICS3U", today);
    }

    /// <summary>The mac's testBothSheetsOpenOnTheCurrentUnit: one offers its hidden days, the other its published ones.</summary>
    [Fact]
    public void BothDialogsOpenOnTheCurrentUnit()
    {
        // Unit 2's day ahead is hidden, so Hide Pages… does not offer it, and Unit 1 has no hidden day.
        string folder = ACourse(false, ("Unit 1, Day 1", "2026-09-08", false), ("Unit 1, Day 2", "2026-09-09", true),
                                ("Unit 2, Day 1", "2026-10-05", false), ("Unit 2, Day 2", "2026-10-07", true),
                                ("Unit 3, Day 1", "2026-11-02", false), ("Unit 3, Day 2", "2026-11-03", true));
        try
        {
            foreach (bool publishing in new[] { true, false })
            {
                var choice = ChoiceIn(folder, publishing, new DateOnly(2026, 10, 6));
                Assert.True(choice.Open.SetEquals(new[] { RowId.Group("unit 2") }), $"publishing: {publishing}");
                Assert.Equal(4, choice.Drawn.Count);   // three units, and Unit 2's one page
            }
        }
        finally { try { Directory.Delete(folder, recursive: true); } catch { } }
    }

    /// <summary>
    /// Opening a dialog reads each page once and plans none (the plan comes
    /// after Continue), and a page neither offered nor a class gets no row. What
    /// a row says is still the page's own title, folder and day.
    /// </summary>
    [Fact]
    public void OpeningADialogPlansNoPage()
    {
        string folder = ACourse(false, ("Unit 1, Day 1", "2026-09-08", false), ("Unit 1, Day 2", "2026-09-09", true));
        try
        {
            string concepts = Path.Combine(folder, "courses", "ICS3U", "Concepts");
            Directory.CreateDirectory(concepts);
            File.WriteAllText(Path.Combine(concepts, "Loops.md"), "---\ntitle: Going round\npublishForSection1: false\n---\n\nLoops.\n");
            File.WriteAllText(Path.Combine(concepts, "Lists.md"), "---\ntitle: Lists\npublishForSection1: true\n---\n\nLists.\n");
            var found = new AssistWorkspace(folder, new FakeLauncher()) { Surface = AssistSurface.Menu }.PagesToTick("ICS3U", 1, publishing: true);
            Assert.Contains(new Page("section1/All Classes/Unit 1, Day 2", "Unit 1, Day 2", "section1/All Classes", true, new DateOnly(2026, 9, 9)), found.Offered);
            var loops = Assert.Single(found.Offered, page => page.Name == "Concepts/Loops");
            Assert.Equal(("Going round", "Concepts", false), (loops.Title, loops.Folder, loops.IsClass));
            Assert.DoesNotContain(found.Offered, page => page.Name is "Concepts/Lists" or "section1/All Classes/Unit 1, Day 1");
            Assert.Equal(new[] { "section1/All Classes/Unit 1, Day 1", "section1/All Classes/Unit 1, Day 2" },
                         found.Classes.Select(page => page.Name).OrderBy(name => name, StringComparer.Ordinal));
        }
        finally { try { Directory.Delete(folder, recursive: true); } catch { } }

        string source = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir.Core", "Assist", "AssistWorkspace.Menu.cs"));
        int start = source.IndexOf("public MenuPages PagesToTick(", StringComparison.Ordinal);
        int end = source.IndexOf("public sealed record MenuClass(", StringComparison.Ordinal);
        Assert.True(start >= 0 && end > start, "PagesToTick is not where this test reads it");
        string body = source[start..end];
        Assert.DoesNotContain("Plan(", body);
        Assert.Equal(2, body.Split("PageToRewrite.TextAt(").Length);
        Assert.Contains("if (!offered && !isClass) continue;", body);
    }

    private static List<string> Files(string folder) =>
        Directory.GetFiles(Path.Combine(folder, "courses", "ICS3U"), "*.md", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(folder, file) + "\n" + File.ReadAllText(file)).OrderBy(text => text, StringComparer.Ordinal).ToList();

    /// <summary>
    /// The mac's testAUnitsBoxWritesWhatTickingItsPagesOneByOneWrote: the same
    /// call, the same files, ONE Undo step, and one Undo takes the unit back.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AUnitsBoxWritesWhatTickingItsPagesOneByOneWrote(bool publishing)
    {
        var classes = new (string, string, bool?)[]
            { ("Unit 1, Day 1", "2026-09-08", null), ("Unit 1, Day 2", "2026-09-09", null), ("Unit 1, Day 3", "2026-09-10", null), ("Unit 2, Day 1", "2026-10-05", null) };
        var scratch = new List<string>();
        try
        {
            var written = new List<List<string>>();
            var calls = new List<string>();
            foreach (bool byTheUnit in new[] { false, true })
            {
                string folder = ACourse(hidden: publishing, classes);
                string listFolder = Directory.CreateTempSubdirectory("plantoir-tick-tree-undo").FullName;
                scratch.AddRange(new[] { folder, listFolder });
                var choice = ChoiceIn(folder, publishing, new DateOnly(2026, 9, 9));
                if (byTheUnit) choice.PressGroup(Unit1);
                else foreach (int day in new[] { 3, 1, 2 }) choice.TickPage($"section1/All Classes/Unit 1, Day {day}", true);
                string[] names = choice.NamesToSend.ToArray();
                Assert.Equal(3, names.Length);
                JsonObject call = publishing ? SectionVerbs.PublishPages("ICS3U", 1, names, plan: false)
                                             : SectionVerbs.HidePages("ICS3U", 1, names, plan: false);
                // Every call has an id of its own; the rest is compared whole.
                Assert.StartsWith("menu-", call["id"]!.ToString());
                Assert.True(call.Remove("id"));
                calls.Add(call.ToJsonString());

                var list = new UndoForThisProcess(listFolder, null);
                var tools = new Plantoir.Mcp.PlantoirTools(
                    new AssistWorkspace(folder, new FakeLauncher(), undo: new UndoHistory()) { Surface = AssistSurface.Menu, UndoList = list });
                var progress = new Progress<ProgressNotificationValue>(_ => { });
                var before = Files(folder);
                if (publishing) await tools.PublishPages("ICS3U", 1, progress, pages: names, preview: false);
                else await tools.UnpublishPages("ICS3U", 1, progress, pages: names, preview: false);
                var after = Files(folder);
                written.Add(after);
                Assert.Equal(3, before.Zip(after).Count(pair => pair.First != pair.Second && pair.First.Contains("Unit 1, Day ")));
                Assert.Single(WindowsActionsOnTheMacFixture.AppliedBegins(listFolder));
                Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
                Assert.Equal(before, Files(folder));
            }
            Assert.Equal(calls[0], calls[1]);
            Assert.Equal(written[0], written[1]);
        }
        finally
        {
            foreach (string folder in scratch) try { Directory.Delete(folder, recursive: true); } catch { }
        }
    }

    // ---- The box itself ----------------------------------------------------

    /// <summary>
    /// A row tells a screen reader the state its box really had, mixed among
    /// them, and the state it has now: neither is guessed from which event came.
    /// </summary>
    [Fact]
    public void ARowTellsTheStateItsBoxHadAndTheStateItHas()
    {
        string row = View("TickRow.cs");
        Assert.Contains("_told = StateSaid(box.IsChecked);\n        box.Checked", row);
        foreach (string change in new[] { "Checked", "Unchecked", "Indeterminate" })
            Assert.Contains($"box.{change} += (_, _) => TellOfTheChange();", row);
        Assert.Contains("var before = _told;\n        var now = StateSaid(_box.IsChecked);\n        _told = now;", row);
        Assert.Contains("RaisePropertyChangedEvent(TogglePatternIdentifiers.ToggleStateProperty, before, now);", row);
        Assert.Contains("public ToggleState ToggleState => StateSaid(_row._box.IsChecked);", row);
    }

    /// <summary>
    /// A unit's or a folder's row is called by its name and its count (ruling
    /// 350.6), in the contract's words, over every page under it whatever the
    /// search shows.
    /// </summary>
    [Fact]
    public void AGroupsRowIsCalledByItsNameAndItsCount()
    {
        string words = ContractLoader.LoadJson("assist-wording.json")["wording"]!["menuPageGroupTickedCount"]!.ToString();
        Assert.Equal("Unit 1, " + words, PageTickTree.SaidOfAGroup("Unit 1", AssistWording.MenuPageGroupTickedCount(5, 12)));

        var choice = AUnit(classes: 3, concepts: 1);
        Assert.Equal("Unit 1, 0 of 3 ticked", PageTickTree.SaidOfAGroup("Unit 1", choice.CountLine(Unit1)));
        choice.SearchFor("Day 1");
        choice.PressGroup(Unit1);
        Assert.Equal("Unit 1, 1 of 3 ticked", PageTickTree.SaidOfAGroup("Unit 1", choice.CountLine(Unit1)));
        choice.PressGroup(Concepts);   // the search does not draw it: unchanged
        Assert.Equal("Concepts, 0 of 1 ticked", PageTickTree.SaidOfAGroup("Concepts", choice.CountLine(Concepts)));
    }

    /// <summary>
    /// The count drawn and the count in the row's name are one value, put there
    /// together, and before the box changes: a screen reader told of the tick
    /// then finds the new count. The count is nowhere else on the row, or a
    /// screen reader could say it twice.
    /// </summary>
    [Fact]
    public void TheCountSaidIsTheCountDrawn()
    {
        string table = View("TickTable.cs");
        int from = table.IndexOf("public static void ShowGroup(", StringComparison.Ordinal);
        string show = table[from..table.IndexOf("\n    }\n", from, StringComparison.Ordinal)];
        int drawn = show.IndexOf("cell.Text = count;", StringComparison.Ordinal);
        int said = show.IndexOf("AutomationProperties.SetName(row.Item, PageTickTree.SaidOfAGroup(row.Offer.Title, count));", StringComparison.Ordinal);
        int box = show.IndexOf("row.Box.IsChecked = ticked;", StringComparison.Ordinal);
        Assert.True(drawn >= 0, "the count is not drawn");
        Assert.True(said > drawn, "the count drawn is not in the row's name");
        Assert.True(box > said, "the box changes before the row's name");
        Assert.DoesNotContain("SetItemStatus", show);
        // Every drawing goes that one way.
        Assert.Contains("TickTable.ShowGroup(row, ticked, choice.CountLine(id), choice.Open.Contains(id));", View("SectionVerbDialog.cs"));
    }

    private static string View(string file) =>
        File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", file)).Replace("\r\n", "\n");

    /// <summary>
    /// A group's box never takes WinUI's own off, on, mixed cycle: every press,
    /// a screen reader's among them, comes to the tree's rule. The row says all
    /// three states, and that it opens and closes.
    /// </summary>
    [Fact]
    public void AGroupsBoxHasNoCycleOfItsOwnAndItsRowSaysMixed()
    {
        Assert.Contains("protected override void OnToggle() => _press();", View("GroupTickBox.cs"));
        string row = View("TickRow.cs");
        Assert.Contains("null => ToggleState.Indeterminate,", row);
        Assert.Contains("if (_row._press is { } press) press();", row);
        Assert.Contains("patternInterface == PatternInterface.ExpandCollapse && _row._setOpen is not null ? this :", row);
        string dialog = View("SectionVerbDialog.cs");
        Assert.Contains("_ => null,", dialog);
        Assert.Contains("table.GroupPressed += row => { choice.PressGroup(ids[row.Index]); Draw(); };", dialog);
        Assert.Contains("private List<string> Ticked() => _pages?.NamesToSend ?? new List<string>();", dialog);
    }
}
