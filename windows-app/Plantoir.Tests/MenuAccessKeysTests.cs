using System.Text.RegularExpressions;
using Plantoir.Core.Models;
using Line = Plantoir.Core.Models.MenuAccessKeys.Line;

namespace Plantoir.Tests;

/// <summary>
/// #1088: every menu title and every named item in the menu bar has one
/// letter, unlike every other shown with it, that stands while the item's own
/// words change. The rule and the lists are <see cref="MenuAccessKeys"/>'; the
/// window's half is read from its source, which this project cannot load.
/// <c>Plantoir.UiTests.MenuAccessKeyUiTests</c> presses the letters.
/// </summary>
public class MenuAccessKeysTests
{
    private static string Source(string name) =>
        File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", name)).Replace("\r\n", "\n");

    private static IReadOnlyList<Line> LinesOf(string menu) => MenuAccessKeys.Menus.Single(one => one.Name == menu).Lines;

    // ---- The letters -------------------------------------------------------------------

    [Fact]
    public void EveryItemHasALetterOfItsOwnThatIsInEveryTitleItShows()
    {
        Assert.Equal(11, MenuAccessKeys.Menus.Count);
        foreach (var menu in MenuAccessKeys.Menus)
        {
            var taken = new HashSet<string>();
            foreach (Line line in menu.Lines)
            {
                string letter = MenuAccessKeys.For(line.Id);
                Assert.Matches("^[A-Z]$", letter);
                Assert.True(taken.Add(letter), $"{menu.Name}: {letter} is given twice, the second time to {line.Id}");
                foreach (string title in line.Titles)
                    Assert.True(title.Contains(letter, StringComparison.OrdinalIgnoreCase), $"{menu.Name}: {letter} is not in \"{title}\"");
            }
        }
    }

    /// <summary>The words that change are all counted: a course's and a club's, and Preview's three.</summary>
    [Fact]
    public void TheListsHoldEveryTitleAnItemCanShow()
    {
        foreach (var (menu, name) in new[] { (SubjectMenuLayout.Menu.Section, "Section"), (SubjectMenuLayout.Menu.Classes, "Classes") })
            foreach (var group in SubjectMenuLayout.Groups(menu))
                foreach (var entry in group)
                {
                    if (entry is not SubjectMenuLayout.Entry.OfItem(var item)) continue;
                    Line line = LinesOf(name).Single(one => one.Id == SubjectMenuLayout.AutomationIdHere(menu, item));
                    Assert.Contains(SubjectMenuLayout.TitleHere(item, ClassNoun.Class)!, line.Titles);
                    Assert.Contains(SubjectMenuLayout.TitleHere(item, ClassNoun.Meeting)!, line.Titles);
                }
        Assert.Equal(new[] { "Preview", "Preview at Last Viewed", "Stop Preview" }, LinesOf("Section").Single(one => one.Id == "sectionPreview").Titles);
        Assert.Equal(new[] { "Preview at Last Viewed", "Preview" }, LinesOf("Section").Single(one => one.Id == "sectionPreviewAlternate").Titles);
    }

    [Fact]
    public void TheBarIsFECSLVHAndMeetingsIsM()
    {
        string[] bar = ["File", "Edit", "Course", "Section", "Classes", "View", "Help"];
        var course = MenuAccessKeys.ForTheBar(ClassNoun.Class);
        Assert.Equal("F E C S L V H", string.Join(" ", bar.Select(title => course[title])));
        var club = MenuAccessKeys.ForTheBar(ClassNoun.Meeting);
        Assert.Equal("F E C S M V H", string.Join(" ", bar.Select(title => club[title])));
    }

    [Fact]
    public void TheEditMenuHasWindowsOwnLetters()
    {
        Assert.Equal("U R T C P", string.Join(" ", LinesOf("Edit").Select(line => MenuAccessKeys.For(line.Id))));
    }

    // ---- The rule ----------------------------------------------------------------------

    [Fact]
    public void InitialsComeFirstThenConsonantsThenVowels()
    {
        Assert.Equal("BUNCKPWAO", string.Concat(MenuAccessKeys.Choices(["Back Up Now"])));
        // A letter missing from one of the titles is no choice.
        Assert.Equal("PRVWEI", string.Concat(MenuAccessKeys.Choices(["Preview", "Stop Preview"])));
        Assert.Equal("AD", string.Concat(MenuAccessKeys.Choices(["Add Class…", "Add Meeting…"])));
    }

    /// <summary>A line keeps its first choice when the one after it has another.</summary>
    [Fact]
    public void TheEarlierItemKeepsItsLetterWhenTheLaterOneHasAnother()
    {
        var letters = MenuAccessKeys.Letters([new Line("one", "Publish"), new Line("two", "Pages")]);
        Assert.Equal("P", letters["one"]);
        Assert.Equal("G", letters["two"]);
    }

    /// <summary>
    /// The first free letter is not enough: "Aa" can only be A, which "Ab"
    /// took. In the real Section menu the plain queue leaves Remove Section
    /// with none (tried 2026-12-24).
    /// </summary>
    [Fact]
    public void AnEarlierItemMovesForOneThatHasNoOtherLetter()
    {
        var letters = MenuAccessKeys.Letters([new Line("one", "Ab"), new Line("two", "Aa")]);
        Assert.Equal("B", letters["one"]);
        Assert.Equal("A", letters["two"]);
        // Through a chain of two.
        letters = MenuAccessKeys.Letters([new Line("one", "Ab"), new Line("two", "Bc"), new Line("three", "Aa")]);
        Assert.Equal("B C A", string.Join(" ", letters["one"], letters["two"], letters["three"]));
    }

    [Fact]
    public void AMenuThatCannotBeFilledFails()
    {
        var failed = Assert.Throws<InvalidOperationException>(() => MenuAccessKeys.Letters([new Line("one", "Aa"), new Line("two", "Aaa")]));
        Assert.Contains("Aaa (two)", failed.Message);
        Assert.Throws<InvalidOperationException>(() => MenuAccessKeys.For("sectionSomethingNew"));
    }

    [Fact]
    public void TheTeachersOwnNamesAreNumberedOneToNineThenNone()
    {
        Assert.Equal("123456789", string.Concat(Enumerable.Range(0, 12).Select(index => MenuAccessKeys.ForAName(index) ?? "")));
        Assert.Equal("9", MenuAccessKeys.ForAName(8));
        Assert.Null(MenuAccessKeys.ForAName(9));
    }

    // ---- The window --------------------------------------------------------------------

    /// <summary>The items written out in the window are the lists', id for id and word for word.</summary>
    [Fact]
    public void TheListsAreTheItemsTheWindowBuilds()
    {
        string source = Source("MainWindow.Menus.cs") + Source("MainWindow.EditMenu.cs");
        var built = new Dictionary<string, List<string>>();
        foreach (Match line in Regex.Matches(source, @"\bAdd\((file|edit|course|view|help), ([^;]*?), ""(\w+)"", "))
        {
            string written = line.Groups[2].Value;
            string title = written.StartsWith('"') ? written.Trim('"') : HelpMenuWordsTests.NamedTitles[written];
            string menu = char.ToUpperInvariant(line.Groups[1].Value[0]) + line.Groups[1].Value[1..];
            if (!built.TryGetValue(menu, out var items)) built[menu] = items = [];
            items.Add($"{line.Groups[3].Value}: {title}");
        }
        Assert.Equal(5, built.Count);
        string[] submenus = ["fileOpenRecent", "courseMoveToGroup", "courseReviseWith"];
        foreach (var (menu, items) in built)
            Assert.Equal(items, LinesOf(menu).Where(line => !submenus.Contains(line.Id)).Select(line => $"{line.Id}: {line.Titles[0]}"));
        Assert.Contains("LocalAssistantMenuItemTitle = \"Local AI Assistant…\";", source);
        Assert.Equal("Local AI Assistant…", LinesOf("Section ▸ Revise With")[^2].Titles[0]);
    }

    /// <summary>An item made in either file is given its letter or its number where it is made; the two greyed lines under Undo and Redo are no commands.</summary>
    [Fact]
    public void NoItemIsMadeWithoutItsLetter()
    {
        int made = 0;
        foreach (string name in new[] { "MainWindow.Menus.cs", "MainWindow.EditMenu.cs" })
        {
            string source = Source(name);
            foreach (Match item in Regex.Matches(source, @"(\w+) = new (?:Toggle|Radio)?(?:MenuFlyoutItem|MenuFlyoutSubItem)\b"))
            {
                string view = item.Groups[1].Value;
                if (view is "_editUndoLine" or "_editRedoLine") continue;
                made++;
                string rest = source[item.Index..source.IndexOf("\n    }\n", item.Index, StringComparison.Ordinal)];
                Assert.True(rest.Contains($"GiveItsLetter({view}, ", StringComparison.Ordinal) || rest.Contains($"NumberTheName({view}, ", StringComparison.Ordinal),
                            $"{name}: {view} is made with no access key");
            }
        }
        Assert.Equal(6, made);   // Add's, Revise With, Open Recent and its folders and Clear Menu, Move to Group
    }

    /// <summary>The letters come from the rule and nowhere else; a submenu and a title own the letters inside them; every title has its own.</summary>
    [Fact]
    public void TheWindowTakesEveryLetterFromTheRule()
    {
        string menus = Source("MainWindow.Menus.cs");
        Assert.DoesNotContain("AccessKey", Source("MainWindow.xaml"));
        Assert.DoesNotContain("AccessKey = \"", menus + Source("MainWindow.EditMenu.cs"));
        Assert.Contains("item.AccessKey = MenuAccessKeys.For(automationId);", menus);
        Assert.Contains("if (item is MenuFlyoutSubItem) item.IsAccessKeyScope = true;", menus);
        Assert.Contains("foreach (var title in AppMenuBar.Items) title.IsAccessKeyScope = true;", menus);
        Assert.Contains("if (MenuAccessKeys.ForAName(index) is { } number) item.AccessKey = number;", menus);
        // Where the letter is drawn, given with the letter in both places a row gets one (EveryLetterIsDrawnOnItsOwnRow, in the window).
        Assert.Equal(2, Regex.Matches(menus, @"\.AccessKey = [^;]*;[^}]*\bDrawTheLetterBesideTheRow\(item\);").Count);
        Assert.Contains("item.KeyTipPlacementMode = KeyTipPlacementMode.Right;", menus);
        foreach (string title in new[] { "File", "Edit", "Course", "Section", "Classes", "View", "Help" })
            Assert.Contains($"{title}Menu.AccessKey = letters[\"{title}\"];", menus);
        // Classes to Meetings and back, with the title.
        Assert.Matches(@"ClassesMenu\.Title = SubjectMenuLayout\.Title\([^;]*, noun\);\s*LetterTheBar\(noun\);", menus);
    }

    /// <summary>Only the menu bar's copy of Move to Group is numbered; a row's own menu is opened with the pointer or the menu key.</summary>
    [Fact]
    public void MoveToGroupIsNumberedInTheMenuBarOnly()
    {
        Assert.Matches(@"Sidebar\.FillMoveToGroup\([^;]*;\s*LetterTheGroups\(\);", Source("MainWindow.Menus.cs"));
        Assert.DoesNotContain("AccessKey", Source(Path.Combine("Views", "SidebarPane.ReferenceGroups.cs")));
    }

    /// <summary>The release of Alt that shows the letters raises no KeyUp, so the Preview button's title is read again when they come or go.</summary>
    [Fact]
    public void ThePreviewTitleIsReadAgainWhenTheLettersComeOrGo()
    {
        string modifier = Source("MainWindow.Modifier.cs");
        Assert.Contains("AccessKeyManager.IsDisplayModeEnabledChanged += TheLettersCameOrWent;", modifier);
        Assert.Contains("AccessKeyManager.IsDisplayModeEnabledChanged -= TheLettersCameOrWent;", modifier);
        Assert.Matches(@"void TheLettersCameOrWent\(object sender, object args\)\s*\{\s*ReadTheModifierAgain\(\);", modifier);
    }

    /// <summary>
    /// While a dialog is open the titles have no letters: taken as the keyboard
    /// goes into it, not given back by the menus being ruled meanwhile, and
    /// back when it closes. <c>MenuAccessKeyUiTests</c> presses them.
    /// </summary>
    [Fact]
    public void WhileADialogIsOpenTheTitlesHaveNoLetters()
    {
        string menus = Source("MainWindow.Menus.cs");
        Assert.Contains("if (DialogGate.IsOpen(Content?.XamlRoot)) TheLettersGiveWayToTheDialog();", Source("MainWindow.EditMenu.cs"));
        Assert.Matches(@"void LetterTheBar\(ClassNoun noun\)\s*\{\s*if \(DialogGate\.IsOpen\(Content\?\.XamlRoot\)\)\s*\{\s*TheLettersGiveWayToTheDialog\(\);\s*return;", menus);
        Assert.Contains("foreach (var title in AppMenuBar.Items) title.AccessKey = string.Empty;", menus);
        Assert.Contains("await DialogGate.WhenFreeAsync(() => IsClosed ? null : Content?.XamlRoot);", menus);
        Assert.Contains("if (!IsClosed) LetterTheBar(SelectedCourseNoun());", menus);
    }

    /// <summary>Alt let go after a click made with it held (Preview's, #514) leaves no letters showing.</summary>
    [Fact]
    public void AltHeldForAClickLeavesNoLettersShowing()
    {
        string modifier = Source("MainWindow.Modifier.cs");
        Assert.Contains("_altWasHeldForAClick = KeyIsDown(VirtualKey.Menu)", modifier);
        Assert.Contains("DispatcherQueue.TryEnqueue(() => AccessKeyManager.ExitDisplayMode());", modifier);
    }

    /// <summary>All seven menus read the keyboard again as they close, Help too: Alt+H leaves the Preview button Alt's title otherwise.</summary>
    [Fact]
    public void EveryMenuReadsTheKeyboardAgainAsItCloses() =>
        Assert.Matches(@"FileMenu, EditMenu, CourseMenu, SectionMenu, ClassesMenu, ViewMenu, HelpMenu \}\)\s*if \(title\.Items\.FirstOrDefault\(\)",
                       Source("MainWindow.Menus.cs"));
}
