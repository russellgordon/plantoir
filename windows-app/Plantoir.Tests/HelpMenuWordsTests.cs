using System.Text.Json;
using System.Text.RegularExpressions;
using Plantoir.Core.Assist;
using Plantoir.Core.Catalogs;
using Plantoir.Core.Models;
using Item = Plantoir.Core.Models.SubjectMenuRules.Item;

namespace Plantoir.Tests;

/// <summary>
/// The menu paths and shortcuts Plantoir Help shows a PC's teacher
/// (<c>help/menu-paths.json</c> → <c>windows</c>, <c>windowsKey</c>, #886) are
/// this app's menu bar's. <c>help/build_help.py</c> checks the mac's column
/// against the mac's menu golden and reads no C#, so the Windows column is
/// checked here: Section and Classes against <see cref="SubjectMenuLayout"/>,
/// which draws them, and the other menus against the lines of
/// <c>MainWindow.Menus.cs</c> and <c>MainWindow.EditMenu.cs</c> that build them.
/// </summary>
public class HelpMenuWordsTests
{
    private const string Separator = " ▸ ";

    /// <summary>
    /// The names a page shows a PC's teacher although Windows has no such menu
    /// item, so that the page has a hole there. None now: <c>quitting.md</c>
    /// names Quit Plantoir only in a <c>{{mac}}</c> run, and says Windows' own
    /// ruled sentence ("To quit Plantoir, close its last window.", #886,
    /// ruling 220.15) in a <c>{{windows}}</c> run. A name only Mac readers
    /// see never belongs here (#1209): which those are is read from the pages.
    /// </summary>
    private static readonly string[] OwedByHelp = [];

    private static readonly string HelpFolder = Path.Combine(ContractLoader.RepositoryRoot, "help");

    /// <summary>A menu path or its shortcut, as a page names it: <c>{{menu:deploy}}</c>, <c>{{key:deploy}}</c>.</summary>
    private static readonly Regex MenuName = new(@"\{\{(?:menu|key):([^{}\n]*)\}\}");

    /// <summary>What a title written as a name in the source says.</summary>
    internal static readonly Dictionary<string, string> NamedTitles = new()
    {
        ["UpdateWording.MenuItem"] = UpdateWording.MenuItem,
        ["CopyPageWording.Templates[\"menuItem\"]"] = CopyPageWording.Templates["menuItem"],
        ["ReferenceCourse.SetSchoolYearMenuItem"] = ReferenceCourse.SetSchoolYearMenuItem,
        ["ReferenceCourse.KeepACopyMenuItem"] = ReferenceCourse.KeepACopyMenuItem,
        ["ReferenceGroupWording.Wording[\"renameGroupMenuItem\"]"] = ReferenceGroupWording.Wording["renameGroupMenuItem"],
        ["ReferenceGroupWording.Wording[\"removeGroupMenuItem\"]"] = ReferenceGroupWording.Wording["removeGroupMenuItem"],
        ["AssistWording.PublishingAndDeployingTitle"] = AssistWording.PublishingAndDeployingTitle,
    };

    private static string Source(string name) =>
        File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", name));

    /// <summary>Every path in the menu bar, with the key it carries or null.</summary>
    private static Dictionary<string, string?> MenuBar()
    {
        string menus = Source("MainWindow.Menus.cs");
        Dictionary<string, string?> paths = AddedItems(menus + Source("MainWindow.EditMenu.cs"));

        // The submenus of File and Course, each made on a line of its own.
        Assert.Contains("_openRecentMenu = new MenuFlyoutSubItem { Text = \"Open Recent\" };", menus);
        Assert.Contains("new MenuFlyoutItem { Text = \"Clear Menu\"", menus);
        paths["File ▸ Open Recent"] = null;
        paths["File ▸ Open Recent ▸ Clear Menu"] = null;
        Assert.Contains("_moveToGroupMenu = new MenuFlyoutSubItem { Text = ReferenceGroupWording.Wording[\"moveToGroupMenuItem\"] };", menus);
        paths["Course ▸ " + ReferenceGroupWording.Wording["moveToGroupMenuItem"]] = null;
        Assert.Contains("AddReviseWith(course, \"course\", \"Revise With\",", menus);
        AddReviseWith(paths, "Course ▸ Revise With", menus);

        // Section and Classes: the layout that draws them.
        foreach (var menu in Enum.GetValues<SubjectMenuLayout.Menu>())
        {
            string title = SubjectMenuLayout.Title(menu, ClassNoun.Class);
            foreach (var group in SubjectMenuLayout.Groups(menu))
                foreach (var entry in group)
                    switch (entry)
                    {
                        case SubjectMenuLayout.Entry.OfItem(var item):
                            paths[title + Separator + SubjectMenuLayout.TitleHere(item, ClassNoun.Class)] = LayoutKey(menus, item);
                            break;
                        case SubjectMenuLayout.Entry.OfSubmenu(var submenu):
                            AddReviseWith(paths, title + Separator + SubjectMenuLayout.Title(submenu), menus);
                            break;
                    }
        }
        Assert.Contains("_previewAlternate = Add(into, \"Preview at Last Viewed\", \"sectionPreviewAlternate\", Item.Preview,", menus);
        paths["Section ▸ Preview at Last Viewed"] = null;

        // Course ▸ Open in Obsidian's key is made after the item, not in its Add.
        Assert.Matches(@"_courseObsidianKey = Key\([^;]*""Ctrl\+Shift\+O""\)", menus);
        Assert.True(paths.ContainsKey("Course ▸ Open in Obsidian"));
        paths["Course ▸ Open in Obsidian"] = "Ctrl+Shift+O";

        // So is Course ▸ Rename's, which Rename Group… takes while a group is selected (ruling 213.8).
        Assert.Matches(@"_courseRenameKey = Key\([^;]*""F2""\)", menus);
        Assert.Contains("rename.KeyboardAccelerators.Add(_courseRenameKey);", menus);
        Assert.True(paths.ContainsKey("Course ▸ Rename"));
        paths["Course ▸ Rename"] = "F2";
        return paths;
    }

    /// <summary>
    /// The items of File, Edit, Course, View and Help, one <c>Add(...)</c>
    /// statement each, with the key each carries or null: the key its
    /// <c>Add</c> registers, or the one a <c>ShowTheKey(item, "key")</c> line
    /// draws beside it without registering it (#949 E3b).
    /// </summary>
    private static Dictionary<string, string?> AddedItems(string source)
    {
        var paths = new Dictionary<string, string?>();
        var pathOfItem = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (Match line in Regex.Matches(source, @"(?:\b(\w+) = )?\bAdd\((file|edit|course|view|help), ([^;]*?), ""\w+"", ([^;]*);"))
        {
            string menu = line.Groups[2].Value;
            string written = line.Groups[3].Value;
            string title = written.StartsWith('"') ? written.Trim('"') : NamedTitles[written];
            string path = char.ToUpperInvariant(menu[0]) + menu[1..] + Separator + title;
            var key = Regex.Match(line.Groups[4].Value, @"""((?:Ctrl|Alt)\+[^""]+|F\d+)""");
            paths[path] = key.Success ? key.Groups[1].Value : null;
            if (line.Groups[1].Success) pathOfItem[line.Groups[1].Value] = path;
        }

        foreach (Match call in Regex.Matches(source, @"(?<!void )\bShowTheKey\(([^;]*)\);"))
        {
            var shown = Regex.Match(call.Groups[1].Value, @"^(\w+), ""([^""]+)""$");
            Assert.True(shown.Success && pathOfItem.ContainsKey(shown.Groups[1].Value),
                        $"{call.Value} shows a key, and this test cannot tell which menu item's or which key");
            paths[pathOfItem[shown.Groups[1].Value]] = shown.Groups[2].Value;
        }
        return paths;
    }

    private static void AddReviseWith(Dictionary<string, string?> paths, string submenu, string menus)
    {
        Assert.Contains("LocalAssistantMenuItemTitle = \"Local AI Assistant…\";", menus);
        Assert.Contains("Add(sub.Items, AssistantSetUpWording.MenuItem, prefix + \"ReviseWithSetUpAnAssistant\", null, run: SetUpAnAssistant);", menus);
        paths[submenu] = null;
        foreach (string title in new[] { ClaudeCodeLauncher.MenuItemTitle, CodexLauncher.MenuItemTitle, CopilotLauncher.MenuItemTitle, "Local AI Assistant…",
                                            Plantoir.Core.Models.SetUp.AssistantSetUpWording.MenuItem })
            paths[submenu + Separator + title] = null;
    }

    /// <summary>The key <c>AddLayoutItem</c> gives an item of Section or Classes, or null.</summary>
    private static string? LayoutKey(string menus, Item item)
    {
        int start = menus.IndexOf($"case Item.{item}:", menus.IndexOf("void AddLayoutItem(", StringComparison.Ordinal), StringComparison.Ordinal);
        if (start < 0) return null;
        string lines = menus[start..menus.IndexOf("return;", start, StringComparison.Ordinal)];
        var key = Regex.Match(lines, @"""(Ctrl\+[^""]+)""");
        return key.Success ? key.Groups[1].Value : null;
    }

    private static string? Text(JsonElement entry, string field) =>
        entry.TryGetProperty(field, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    /// <summary>
    /// The names of menu paths and shortcuts on a page: every one, or, with
    /// <paramref name="asAPcShowsIt"/>, without the <c>{{mac}}</c> runs, whose
    /// markers are lines of their own (<c>help/helpbook/markdown.py</c>).
    /// </summary>
    private static HashSet<string> MenuNamesOn(string page, bool asAPcShowsIt)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        bool inAMacRun = false;
        foreach (string written in page.Split('\n'))
        {
            string line = written.Trim();
            if (line == "{{mac}}") inAMacRun = true;
            if (line == "{{/mac}}") inAMacRun = false;
            if (inAMacRun && asAPcShowsIt) continue;
            foreach (Match name in MenuName.Matches(line)) names.Add(name.Groups[1].Value.Trim());
        }
        return names;
    }

    /// <summary>The pages the outline keeps out of Windows' Help (<c>platforms</c> without <c>windows</c>).</summary>
    private static HashSet<string> PagesNotOnWindows(string outlineJson)
    {
        var left = new HashSet<string>(StringComparer.Ordinal);
        using var outline = JsonDocument.Parse(outlineJson);
        foreach (var section in outline.RootElement.GetProperty("sections").EnumerateArray())
            foreach (var page in section.GetProperty("pages").EnumerateArray())
            {
                if (!page.TryGetProperty("platforms", out var platforms)) continue;
                bool onWindows = false;
                foreach (var platform in platforms.EnumerateArray())
                    if (platform.GetString() == "windows") onWindows = true;
                if (!onWindows) left.Add(page.GetProperty("id").GetString()!);
            }
        return left;
    }

    /// <summary>#1209: who a name is shown to is read from the page: a <c>{{mac}}</c> run is not a PC's, and everything else is.</summary>
    [Fact]
    public void ANameOnlyInAMacRunIsNotShownToAPcsTeacher()
    {
        const string page = """
            Choose {{menu:everyone}} ({{key:aShortcut}}).

            {{mac}}
            Choose {{menu:macOnly}}, or press {{key:macShortcut}}. Then {{menu:both}}.
            {{/mac}}

            {{windows}}
            Choose {{menu:pcOnly}}, then {{menu:both}}.
            {{/windows}}

            {{assistant}}
            Choose {{menu:assistant}}.
            {{/assistant}}
            """;
        Assert.Equal(["aShortcut", "assistant", "both", "everyone", "pcOnly"], InOrder(MenuNamesOn(page, asAPcShowsIt: true)));
        Assert.Equal(["aShortcut", "assistant", "both", "everyone", "macOnly", "macShortcut", "pcOnly"],
                     InOrder(MenuNamesOn(page, asAPcShowsIt: false)));
    }

    private static List<string> InOrder(IEnumerable<string> names)
    {
        var ordered = new List<string>(names);
        ordered.Sort(StringComparer.Ordinal);
        return ordered;
    }

    /// <summary>
    /// What Help shows a PC's teacher, held against the menu bar: the paths and
    /// keys that are wrong, and the names with no Windows path at all. A name
    /// only Mac readers see is in neither (#1209).
    /// </summary>
    private static (List<string> Wrong, List<string> Holes) Judge(
        IEnumerable<(string Id, string Text)> pages, string outlineJson, string menuPathsJson, Dictionary<string, string?> menuBar)
    {
        var shown = new HashSet<string>(StringComparer.Ordinal);
        var shownOnAPc = new HashSet<string>(StringComparer.Ordinal);
        HashSet<string> notOnWindows = PagesNotOnWindows(outlineJson);
        foreach (var page in pages)
        {
            shown.UnionWith(MenuNamesOn(page.Text, asAPcShowsIt: false));
            if (!notOnWindows.Contains(page.Id))
                shownOnAPc.UnionWith(MenuNamesOn(page.Text, asAPcShowsIt: true));
        }
        Assert.NotEmpty(shownOnAPc);

        using var registry = JsonDocument.Parse(menuPathsJson);
        var wrong = new List<string>();
        var holes = new List<string>();
        foreach (var entry in registry.RootElement.GetProperty("entries").EnumerateObject())
        {
            if (shown.Contains(entry.Name) && !shownOnAPc.Contains(entry.Name)) continue;   // only Mac readers see it
            string? path = Text(entry.Value, "windows");
            string? key = Text(entry.Value, "windowsKey");
            if (path is null)
            {
                if (shownOnAPc.Contains(entry.Name)) holes.Add(entry.Name);
                continue;
            }
            if (!menuBar.TryGetValue(path, out string? drawnKey))
                wrong.Add($"{entry.Name}: the menu bar has no \"{path}\"");
            else if (drawnKey != key)
                wrong.Add($"{entry.Name}: \"{path}\" carries {drawnKey ?? "no key"} in the menu bar and {key ?? "no key"} in Help");
        }
        return (wrong, holes);
    }

    /// <summary>
    /// #1209 through the judging itself, on made pages, since no real page has
    /// a Mac-only menu name today: a name only Mac readers see is not held
    /// against Windows, by its run or by its page, and the same path shown to
    /// a PC's teacher is.
    /// </summary>
    [Fact]
    public void APathOnlyMacReadersSeeIsNotHeldAgainstTheWindowsMenuBar()
    {
        const string everyonesPage = """
            Choose {{menu:right}} or {{menu:both}}. Then {{menu:pcHole}}.

            {{mac}}
            Choose {{menu:macOnly}}, {{menu:macHole}} or {{menu:both}}.
            {{/mac}}
            """;
        const string outline = """
            { "sections": [ { "pages": [
              { "id": "everyones" },
              { "id": "macs", "platforms": ["mac", "web"] } ] } ] }
            """;
        const string menuPaths = """
            { "entries": {
              "right": { "windows": "File ▸ Right", "windowsKey": "Ctrl+R" },
              "macOnly": { "windows": "Edit ▸ Only on a Mac" },
              "macHole": { "windows": null },
              "both": { "windows": "Edit ▸ On Both" },
              "onAMacsPage": { "windows": "Edit ▸ On a Mac's Page" },
              "pcHole": { "windows": null } } }
            """;
        var (wrong, holes) = Judge([("everyones", everyonesPage), ("macs", "Choose {{menu:onAMacsPage}}.")], outline, menuPaths,
                                   new Dictionary<string, string?> { ["File ▸ Right"] = "Ctrl+R" });
        Assert.Equal("both: the menu bar has no \"Edit ▸ On Both\"", string.Join("\n", wrong));
        Assert.Equal("pcHole", string.Join("\n", holes));
    }

    /// <summary>
    /// A key drawn by a <c>ShowTheKey</c> line is its item's, in any menu, and
    /// Help is held to it: another key named in Help, a key on an item that
    /// shows none, and a shown key Help leaves out are each wrong.
    /// </summary>
    [Fact]
    public void AKeyShownBesideAnItemIsTheKeyHelpMustName()
    {
        const string source = """
            _first = Add(edit, "First", "editFirst", null, null, () => Use(1));
            _second = Add(view, "Second", "viewSecond", null, null, () => Use(2));
            _third = Add(edit, "Third", "editThird", null, null, () => Use(3));
            Add(file, "Fourth", "fileFourth", null, Key(VirtualKey.D, VirtualKeyModifiers.Control, "Ctrl+D"), () => Use(4));
            _fifth = Add(edit, "Fifth", "editFifth", null, null, () => Use(5));
            ShowTheKey(_first, "Ctrl+A");
            ShowTheKey(_second, "Ctrl+B");
            ShowTheKey(_fifth, "Ctrl+E");
            private static void ShowTheKey(MenuFlyoutItem item, string key) => item.KeyboardAcceleratorTextOverride = key;
            """;
        const string outline = """{ "sections": [ { "pages": [ { "id": "page" } ] } ] }""";
        const string menuPaths = """
            { "entries": {
              "first": { "windows": "Edit ▸ First", "windowsKey": "Ctrl+A" },
              "second": { "windows": "View ▸ Second", "windowsKey": "Ctrl+Shift+B" },
              "third": { "windows": "Edit ▸ Third", "windowsKey": "Ctrl+C" },
              "fourth": { "windows": "File ▸ Fourth", "windowsKey": "Ctrl+D" },
              "fifth": { "windows": "Edit ▸ Fifth" } } }
            """;
        var (wrong, _) = Judge([("page", "Choose {{menu:first}}.")], outline, menuPaths, AddedItems(source));
        Assert.Equal(["second: \"View ▸ Second\" carries Ctrl+B in the menu bar and Ctrl+Shift+B in Help",
                      "third: \"Edit ▸ Third\" carries no key in the menu bar and Ctrl+C in Help",
                      "fifth: \"Edit ▸ Fifth\" carries Ctrl+E in the menu bar and no key in Help"], wrong);
    }

    [Fact]
    public void EveryMenuPathAndKeyHelpShowsIsThisMenuBars()
    {
        var pages = new List<(string Id, string Text)>();
        foreach (string file in Directory.EnumerateFiles(Path.Combine(HelpFolder, "pages"), "*.md"))
            pages.Add((Path.GetFileNameWithoutExtension(file), File.ReadAllText(file)));
        var (wrong, holes) = Judge(pages, File.ReadAllText(Path.Combine(HelpFolder, "outline.json")),
                                   File.ReadAllText(Path.Combine(HelpFolder, "menu-paths.json")), MenuBar());
        Assert.True(wrong.Count == 0, "help/menu-paths.json is not this app's menu bar:\n" + string.Join("\n", wrong));
        Assert.True(InOrder(OwedByHelp).SequenceEqual(InOrder(holes)),
            "Names Help shows a PC's teacher that have no Windows menu path: " + string.Join(", ", InOrder(holes)) +
            ". Expected: " + string.Join(", ", OwedByHelp) +
            ". Give a new one its path, or put it in a {{mac}} run; take a mended one out of OwedByHelp.");
    }
}
